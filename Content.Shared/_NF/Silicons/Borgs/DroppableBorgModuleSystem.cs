using Content.Shared._NF.Interaction.Systems;
using Content.Shared.Popups;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Utility;

namespace Content.Shared._NF.Silicons.Borgs;

public sealed partial class DroppableBorgModuleSystem : EntitySystem
{
    [Dependency] private HandPlaceholderSystem _placeholder = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DroppableBorgModuleComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<DroppableBorgModuleComponent, BorgCanInsertModuleEvent>(OnCanInsertModule);
        SubscribeLocalEvent<DroppableBorgModuleComponent, BorgModuleSelectedEvent>(OnModuleSelected);
        SubscribeLocalEvent<DroppableBorgModuleComponent, BorgModuleUnselectedEvent>(OnModuleUnselected);
    }

    private void OnMapInit(Entity<DroppableBorgModuleComponent> ent, ref MapInitEvent args)
    {
        WgFill(ent); // WOLFGATE(Cyborgs): also run for a module saved before it had these items
    }

    private void WgFill(Entity<DroppableBorgModuleComponent> ent) // WOLFGATE(Cyborgs): was the body of OnMapInit
    {
        _container.EnsureContainer<Container>(ent, ent.Comp.ContainerId);
        var placeholders = _container.EnsureContainer<Container>(ent, ent.Comp.PlaceholderContainerId);

        foreach (var slot in ent.Comp.Items)
        {
            // only the server runs mapinit, this wont make clientside entities
            var successful = TrySpawnInContainer(slot.Id, ent, ent.Comp.ContainerId, out var item);
            // this would only fail if the current entity is being terminated, which is impossible for mapinit
            DebugTools.Assert(successful, $"Somehow failed to insert {ToPrettyString(item)} into {ToPrettyString(ent)}");
            _placeholder.SpawnPlaceholder(placeholders, item!.Value, slot.Id, slot.Whitelist);
        }

        Dirty(ent);
    }

    private void OnCanInsertModule(Entity<DroppableBorgModuleComponent> ent, ref BorgCanInsertModuleEvent args)
    {
        if (args.Cancelled)
            return;

        foreach (var module in args.Chassis.Comp.ModuleContainer.ContainedEntities)
        {
            if (!TryComp<DroppableBorgModuleComponent>(module, out var comp))
                continue;

            if (comp.ModuleId != ent.Comp.ModuleId)
                continue;

            if (args.User is { } user)
                _popup.PopupEntity(Loc.GetString("borg-module-duplicate"), args.Chassis, user); // event is only raised by server so not using PopupClient
            args.Cancelled = true;
            return;
        }
    }

    // WOLFGATE(Cyborgs) START: item modules share the cyborg's three module slots; selecting one only refreshes its storage
    private void OnModuleSelected(Entity<DroppableBorgModuleComponent> ent, ref BorgModuleSelectedEvent args)
    {
        WgRefresh(ent);
    }

    private void OnModuleUnselected(Entity<DroppableBorgModuleComponent> ent, ref BorgModuleUnselectedEvent args)
    {
        // The server tray stows the module's slotted items before refreshing; do not duplicate them here.
    }
    // WOLFGATE END
}

/// <summary>
/// Event raised on a module to check if it can be installed.
/// This should exist upstream but doesn't.
/// </summary>
[ByRefEvent]
public record struct BorgCanInsertModuleEvent(Entity<BorgChassisComponent> Chassis, EntityUid? User, bool Cancelled = false);
