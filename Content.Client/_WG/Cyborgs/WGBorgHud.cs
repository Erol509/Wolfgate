using System.Linq;
using System.Numerics;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Systems.Hotbar.Widgets;
using Content.Shared._WG.Cyborgs;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.Cyborgs;

/// <summary>
/// SS13-style cyborg HUD drawn over the game screen: the modular interface (PDA) icon, the three numbered module
/// slots, the store button and the model/equipment-tray icon share a bottom row, and the tray grid opens above it.
/// </summary>
public sealed partial class WGBorgHud : LayoutContainer
{
    private const string RsiPath = "/Textures/_WG/Cyborgs/Hud/screen_cyborg.rsi";
    private const string PdaRsiPath = "/Textures/Objects/Devices/pda.rsi";
    private const int TileSize = 72;
    private const int IconSize = 56;
    private const int ModelIconSize = 60;
    private const int GridColumns = 9;
    private const float BarGap = 4f;
    private const float GridGap = 4f;
    private const float BottomMargin = 14f;
    private const float PanelGap = 18f;
    private const float PanelMaxHeight = 480f;
    private const float PanelPadding = 16f;

    private static readonly Color[] SlotNumberColors =
    {
        Color.FromHex("#FF0000"),
        Color.FromHex("#FF9900"),
        Color.FromHex("#00CC00"),
    };

    private static readonly Color Unavailable = new(0.55f, 0.55f, 0.55f, 0.6f);

    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IResourceCache _cache = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    private SpriteSystem Sprite => _entMan.System<SpriteSystem>();
    private readonly WGBorgHudClientSystem _client;
    private readonly RSI _rsi;
    private readonly RSI _pdaRsi;
    private readonly PanelContainer _trayPanel;
    private readonly ScrollContainer _trayScroll;
    private readonly GridContainer _trayGrid;
    private readonly BoxContainer _bottomBar;
    private WGBorgHudStateEvent? _state;
    private HotbarGui? _hiddenHotbar;
    private string _traySignature = string.Empty;
    private string _barSignature = string.Empty;
    private bool _trayOpen;
    private bool _hadState;
    private string _modelIconState = string.Empty;

    public bool TrayOpen => _trayOpen;

    public int SlotButtonCount { get; private set; }

    public int TrayItemCount => _state?.Tray.Count ?? 0;

    public string ModelIconState => _modelIconState;

    public Vector2 BottomBarPosition => _bottomBar.Position;

    public Vector2 BottomBarSize => _bottomBar.Size;

    public WGBorgHud(WGBorgHudClientSystem client)
    {
        _client = client;
        IoCManager.InjectDependencies(this);
        _rsi = _cache.GetResource<RSIResource>(new ResPath(RsiPath)).RSI;
        _pdaRsi = _cache.GetResource<RSIResource>(new ResPath(PdaRsiPath)).RSI;

        Name = "WGBorgHud";
        MouseFilter = MouseFilterMode.Ignore;
        HorizontalExpand = true;
        VerticalExpand = true;
        Visible = false;

        _trayGrid = new GridContainer
        {
            Columns = GridColumns,
            HSeparationOverride = (int) GridGap,
            VSeparationOverride = (int) GridGap,
            HorizontalExpand = true,
            VerticalExpand = true,
        };

        _trayScroll = new ScrollContainer
        {
            HScrollEnabled = false,
            HorizontalExpand = true,
            VerticalExpand = true,
            Margin = new Thickness(8),
            MouseFilter = MouseFilterMode.Stop,
        };
        _trayScroll.AddChild(_trayGrid);

        _trayPanel = new PanelContainer
        {
            Visible = false,
            MouseFilter = MouseFilterMode.Stop,
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = Color.FromHex("#1B1F1DD1"),
                BorderColor = Color.FromHex("#0D0F0ECC"),
                BorderThickness = new Thickness(3),
            },
        };
        _trayPanel.AddChild(_trayScroll);
        AddChild(_trayPanel);

        _bottomBar = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = (int) BarGap,
            Visible = false,
            MouseFilter = MouseFilterMode.Ignore,
        };
        AddChild(_bottomBar);
    }

    /// <summary>Applies the latest server state, or hides the HUD when there is none.</summary>
    public void SetState(WGBorgHudStateEvent? state)
    {
        if (state == null || !state.Visible)
        {
            _state = null;
            _hadState = false;
            _trayOpen = false;
            _traySignature = string.Empty;
            _barSignature = string.Empty;
            Visible = false;
            _trayPanel.Visible = false;
            _bottomBar.Visible = false;
            RestoreHotbar();
            return;
        }

        var becameActive = !_hadState;
        _state = state;
        _hadState = true;
        if (becameActive)
            _trayOpen = false;

        Visible = true;
        _bottomBar.Visible = true;
        ApplyHotbar();
        RebuildBottomBar(state);
        RebuildTray(state);
        _trayPanel.Visible = _trayOpen;
        PositionHud();
    }

    /// <summary>Opens or closes the equipment tray grid.</summary>
    public void ToggleTray()
    {
        _trayOpen = !_trayOpen;
        if (_state == null)
            return;

        _trayPanel.Visible = _trayOpen;
        PositionHud();
    }

    /// <summary>Restores the stock hand hotbar when the HUD is removed.</summary>
    public void RestoreHotbar()
    {
        if (_hiddenHotbar != null)
        {
            _hiddenHotbar.WgSetBorgHud(false);
            _hiddenHotbar = null;
        }
    }

    private void ApplyHotbar()
    {
        var hotbar = _ui.GetActiveUIWidgetOrNull<HotbarGui>();
        if (hotbar == _hiddenHotbar)
            return;

        _hiddenHotbar?.WgSetBorgHud(false);
        _hiddenHotbar = hotbar;
        _hiddenHotbar?.WgSetBorgHud(true);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (!VisibleInTree)
            return;

        ApplyHotbar();
        PositionHud();
    }

    private void PositionHud()
    {
        if (Size.X <= 0f || Size.Y <= 0f)
            return;

        var view = GameViewBounds();
        if (view.Width <= 0f || view.Height <= 0f)
            return;

        var barWidth = _bottomBar.ChildCount > 0
            ? _bottomBar.ChildCount * TileSize + (_bottomBar.ChildCount - 1) * BarGap
            : 0f;
        var barX = view.Left + MathF.Max(8f, (view.Width - barWidth) / 2f);
        var barPos = new Vector2(barX, view.Bottom - TileSize - BottomMargin);
        Place(_bottomBar, barPos, new Vector2(barWidth, TileSize));

        if (!_trayPanel.Visible)
            return;

        var count = TrayItemCount;
        var cols = Math.Max(1, Math.Min(GridColumns, count));
        var rows = Math.Max(1, (count + GridColumns - 1) / GridColumns);
        var gridWidth = cols * TileSize + (cols - 1) * GridGap;
        var gridHeight = rows * TileSize + (rows - 1) * GridGap;
        var panelWidth = MathF.Max(500f, gridWidth + PanelPadding + 6f);
        var panelHeight = MathF.Min(PanelMaxHeight, gridHeight + PanelPadding + 6f);
        var panelX = Math.Clamp(
            view.Left + (view.Width - panelWidth) / 2f,
            view.Left + 8f,
            MathF.Max(view.Left + 8f, view.Right - panelWidth - 8f));
        var panelPos = new Vector2(panelX, MathF.Max(view.Top + 8f, barPos.Y - panelHeight - PanelGap));
        Place(_trayPanel, panelPos, new Vector2(panelWidth, panelHeight));
    }

    /// <summary>
    /// Center on the game view itself rather than the whole window: the separated-chat layout puts the chat panel
    /// on the right, which would otherwise drag the HUD toward the health doll.
    /// </summary>
    private UIBox2 GameViewBounds()
    {
        if (_ui.ActiveScreen?.GetWidget<MainViewport>() is { VisibleInTree: true, Width: > 0f, Height: > 0f } viewport)
            return UIBox2.FromDimensions(viewport.GlobalPosition - GlobalPosition, viewport.Size);
        return new UIBox2(Vector2.Zero, Size);
    }

    private static void Place(Control control, Vector2 position, Vector2 size)
    {
        LayoutContainer.SetPosition(control, position);
        LayoutContainer.SetMarginRight(control, position.X + size.X);
        LayoutContainer.SetMarginBottom(control, position.Y + size.Y);
    }

    private void RebuildTray(WGBorgHudStateEvent state)
    {
        var signature = string.Join("|", state.Tray.Select(entry =>
            $"{entry.Module}:{entry.Index}:{entry.Droppable}:{entry.Prototype}:{entry.Active}:{entry.Available}:{entry.StackCount}:{entry.Refillable}"));
        if (_traySignature == signature)
            return;

        _traySignature = signature;
        _trayGrid.Children.Clear();

        foreach (var entry in state.Tray)
        {
            var module = entry.Module;
            var index = entry.Index;
            var droppable = entry.Droppable;
            var tooltip = !entry.Available
                ? Loc.GetString("wg-borg-ui-tray-unavailable", ("name", entry.Name))
                : entry.StackCount > 0
                    ? Loc.GetString(entry.Refillable
                            ? "wg-borg-ui-tray-tooltip-stack-refill"
                            : "wg-borg-ui-tray-tooltip-stack",
                        ("name", entry.Name),
                        ("count", entry.StackCount))
                    : Loc.GetString("wg-borg-ui-tray-tooltip", ("name", entry.Name));
            var button = WgMakeGridTile(entry.Prototype, tooltip, entry.Active, entry.Available,
                entry.StackCount);
            button.OnPressed += _ => _client.Select(module, index, droppable);
            _trayGrid.AddChild(button);
        }

        if (state.Tray.Count == 0)
        {
            _trayGrid.AddChild(new Label
            {
                Text = Loc.GetString("wg-borg-hud-tray-empty"),
                FontColorOverride = Color.FromHex("#A8B2AB"),
                Margin = new Thickness(8),
                MouseFilter = MouseFilterMode.Ignore,
            });
        }
    }

    private void RebuildBottomBar(WGBorgHudStateEvent state)
    {
        var signature = string.Join("|", new[]
        {
            state.ModelIcon,
            state.ActiveSlot.ToString(),
            string.Join(",", state.SlotPrototypes),
            string.Join(",", state.SlotNames),
            string.Join(",", state.SlotAvailable),
            string.Join(",", state.SlotStackCounts),
            string.Join(",", state.SlotRefillable),
        });
        if (_barSignature == signature)
            return;

        _barSignature = signature;
        _bottomBar.Children.Clear();

        var pdaButton = WgMakeIconButton(_pdaRsi, "pda", Loc.GetString("wg-borg-hud-pda-tooltip"));
        pdaButton.OnPressed += _ => _client.OpenPda();
        _bottomBar.AddChild(pdaButton);

        SlotButtonCount = state.SlotCount;
        for (var i = 0; i < state.SlotCount; i++)
        {
            var prototype = i < state.SlotPrototypes.Count ? state.SlotPrototypes[i] : string.Empty;
            var name = i < state.SlotNames.Count ? state.SlotNames[i] : string.Empty;
            var available = i >= state.SlotAvailable.Count || state.SlotAvailable[i];
            var stackCount = i < state.SlotStackCounts.Count ? state.SlotStackCounts[i] : 0;
            var refillable = i < state.SlotRefillable.Count && state.SlotRefillable[i];
            var filled = !string.IsNullOrEmpty(prototype) && !string.IsNullOrEmpty(name);
            var active = i == state.ActiveSlot;
            var slot = i;
            var tooltip = !filled
                ? Loc.GetString("wg-borg-ui-slot-empty", ("slot", i + 1))
                : !available
                    ? Loc.GetString("wg-borg-ui-slot-missing", ("slot", i + 1), ("name", name))
                    : stackCount > 0
                        ? Loc.GetString(refillable
                                ? "wg-borg-ui-slot-tooltip-stack-refill"
                                : "wg-borg-ui-slot-tooltip-stack",
                            ("slot", i + 1),
                            ("name", name),
                            ("count", stackCount))
                        : Loc.GetString("wg-borg-ui-slot-tooltip", ("slot", i + 1), ("name", name));
            var button = WgMakeSlotButton(i, prototype, filled, available, active, stackCount, tooltip);
            if (filled)
                button.OnPressed += _ => _client.ActivateSlot(slot);
            _bottomBar.AddChild(button);
        }

        var storeButton = WgMakeIconButton(_rsi, "store", Loc.GetString("wg-borg-hud-store-tooltip"));
        storeButton.OnPressed += _ => _client.StoreActive();
        _bottomBar.AddChild(storeButton);

        var trayButton = WgMakeTrayButton(state.ModelIcon);
        trayButton.OnPressed += _ => ToggleTray();
        _bottomBar.AddChild(trayButton);
    }

    private Button WgMakeTrayButton(string modelIcon)
    {
        var button = WgMakeEmptyTile(Loc.GetString("wg-borg-hud-tray-tooltip"));
        var iconName = _rsi.TryGetState(modelIcon, out _) ? modelIcon : "standard";
        _modelIconState = iconName;
        if (_rsi.TryGetState(iconName, out var state))
        {
            button.AddChild(new TextureRect
            {
                Texture = state.Frame0,
                Stretch = TextureRect.StretchMode.Scale,
                SetSize = new Vector2(ModelIconSize, ModelIconSize),
                MinSize = new Vector2(ModelIconSize, ModelIconSize),
                HorizontalAlignment = Control.HAlignment.Center,
                VerticalAlignment = Control.VAlignment.Center,
                MouseFilter = MouseFilterMode.Ignore,
            });
        }

        return button;
    }

    private Button WgMakeIconButton(RSI rsi, string stateName, string tooltip)
    {
        var button = WgMakeEmptyTile(tooltip);
        if (rsi.TryGetState(stateName, out var state))
        {
            button.AddChild(new TextureRect
            {
                Texture = state.Frame0,
                Stretch = TextureRect.StretchMode.Scale,
                SetSize = new Vector2(IconSize, IconSize),
                MinSize = new Vector2(IconSize, IconSize),
                HorizontalAlignment = Control.HAlignment.Center,
                VerticalAlignment = Control.VAlignment.Center,
                MouseFilter = MouseFilterMode.Ignore,
            });
        }

        return button;
    }

    private Button WgMakeSlotButton(int slot,
        string prototype,
        bool filled,
        bool available,
        bool active,
        int stackCount,
        string tooltip)
    {
        var button = WgMakeEmptyTile(tooltip);
        var backgroundName = active ? $"inv{slot + 1}-active" : $"inv{slot + 1}";
        if (_rsi.TryGetState(backgroundName, out var background))
        {
            button.AddChild(new TextureRect
            {
                Texture = background.Frame0,
                Stretch = TextureRect.StretchMode.Scale,
                SetSize = new Vector2(TileSize, TileSize),
                MinSize = new Vector2(TileSize, TileSize),
                HorizontalAlignment = Control.HAlignment.Center,
                VerticalAlignment = Control.VAlignment.Center,
                MouseFilter = MouseFilterMode.Ignore,
            });
        }

        if (filled)
        {
            var icon = new TextureRect
            {
                Texture = Sprite.Frame0(new SpriteSpecifier.EntityPrototype(prototype)),
                Stretch = TextureRect.StretchMode.Scale,
                SetSize = new Vector2(IconSize, IconSize),
                MinSize = new Vector2(IconSize, IconSize),
                HorizontalAlignment = Control.HAlignment.Center,
                VerticalAlignment = Control.VAlignment.Center,
                Modulate = available ? Color.White : Unavailable,
                MouseFilter = MouseFilterMode.Ignore,
            };
            button.AddChild(icon);
        }

        button.AddChild(new Label
        {
            Text = (slot + 1).ToString(),
            StyleClasses = { "LabelBig" },
            FontColorOverride = SlotNumberColors[slot % SlotNumberColors.Length],
            HorizontalAlignment = Control.HAlignment.Left,
            VerticalAlignment = Control.VAlignment.Top,
            Margin = new Thickness(4, 0, 0, 0),
            MouseFilter = MouseFilterMode.Ignore,
        });

        if (stackCount > 0)
            WgAddStackLabel(button, stackCount);

        return button;
    }

    private static void WgAddStackLabel(Button button, int count)
    {
        button.AddChild(new Label
        {
            Text = count.ToString(),
            FontColorOverride = Color.White,
            HorizontalAlignment = Control.HAlignment.Right,
            VerticalAlignment = Control.VAlignment.Bottom,
            Margin = new Thickness(0, 0, 5, 0),
            MouseFilter = MouseFilterMode.Ignore,
        });
    }

    private static Button WgMakeEmptyTile(string tooltip)
    {
        return new Button
        {
            MinSize = new Vector2(TileSize, TileSize),
            SetSize = new Vector2(TileSize, TileSize),
            StyleBoxOverride = new StyleBoxFlat { BackgroundColor = Color.Transparent },
            ToolTip = tooltip,
            MouseFilter = MouseFilterMode.Stop,
        };
    }

    private Button WgMakeGridTile(string prototype, string tooltip, bool active, bool available, int stackCount)
    {
        var button = new Button
        {
            MinSize = new Vector2(TileSize, TileSize),
            SetSize = new Vector2(TileSize, TileSize),
            ToolTip = tooltip,
            MouseFilter = MouseFilterMode.Stop,
            StyleBoxOverride = new StyleBoxFlat
            {
                BackgroundColor = !available
                    ? Color.FromHex("#2C2F2DC0")
                    : active
                        ? Color.FromHex("#3D5944D1")
                        : Color.FromHex("#474D49D1"),
                BorderColor = !available
                    ? Color.FromHex("#1B1D1CCC")
                    : active
                        ? Color.FromHex("#93D395D1")
                        : Color.FromHex("#151817CC"),
                BorderThickness = new Thickness(2),
            },
        };

        if (!string.IsNullOrEmpty(prototype))
        {
            var icon = new TextureRect
            {
                Texture = Sprite.Frame0(new SpriteSpecifier.EntityPrototype(prototype)),
                Stretch = TextureRect.StretchMode.Scale,
                SetSize = new Vector2(IconSize, IconSize),
                MinSize = new Vector2(IconSize, IconSize),
                HorizontalAlignment = Control.HAlignment.Center,
                VerticalAlignment = Control.VAlignment.Center,
                Modulate = available ? Color.White : Unavailable,
                MouseFilter = MouseFilterMode.Ignore,
            };
            button.AddChild(icon);
        }

        if (stackCount > 0)
            WgAddStackLabel(button, stackCount);

        return button;
    }
}
