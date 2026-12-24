using System.Linq;
using Content.Shared._NF.Interaction.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Silicons.Borgs.Components;

namespace Content.Server.Silicons.Borgs;

public sealed partial class BorgSystem
{
    /// <summary>
    /// Starts a selected module on its first built-in tool, or on the first tray item in the SS13 module mode.
    /// </summary>
    private void WgSelectFirstTool(EntityUid chassis, EntityUid module)
    {
        if (!WgIsSs13Mode(chassis))
        {
            WgSelectFirstToolLegacy(chassis, module);
            return;
        }

        if (!TryComp<BorgChassisComponent>(chassis, out var component) ||
            !TryComp<HandsComponent>(chassis, out var hands))
            return;

        var tray = WgEnsureTray(chassis);
        RefreshModuleTray(chassis);
        WgEnsureSlotHands(chassis, component, tray);

        for (var i = 0; i < tray.Slots.Count; i++)
        {
            if (tray.SlotModules[i] != module)
                continue;

            var oldFlag = _wgUpdatingTray;
            _wgUpdatingTray = true;
            try
            {
                _hands.TrySetActiveHand(chassis, WgSlotHandName(i), hands);
            }
            finally
            {
                _wgUpdatingTray = oldFlag;
            }

            return;
        }

        var entry = tray.Entries.FirstOrDefault(e => e.Module == module);
        if (entry == null)
            return;

        TrySelectTrayItem(chassis, entry.Module, entry.Index, entry.Droppable, entry.Item);
    }

    /// <summary>
    /// Stock behavior: starts a selected module on its first built-in tool, or else on its first hand that holds
    /// something.
    /// </summary>
    private void WgSelectFirstToolLegacy(EntityUid chassis, EntityUid module)
    {
        if (!TryComp<HandsComponent>(chassis, out var hands))
            return;

        string? first = null;
        var tools = CompOrNull<ItemBorgModuleComponent>(module)?.ProvidedItems;
        foreach (var name in hands.SortedHands)
        {
            if (tools != null && tools.ContainsKey(name))
            {
                first = name;
                break;
            }

            if (first == null && hands.Hands[name].HeldEntity is { } held && !HasComp<HandPlaceholderComponent>(held))
                first = name;
        }

        if (first != null)
            _hands.TrySetActiveHand(chassis, first, hands);
    }
}
