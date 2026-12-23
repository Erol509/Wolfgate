using Content.Shared._NF.Interaction.Components;
using Content.Shared.Hands.Components;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Shared._NF.Silicons.Borgs;

public sealed partial class DroppableBorgModuleSystem
{
    /// <summary>
    /// Brings a stowed module up to date with its prototype: something stowed for each hand, and each hand's current
    /// whitelist. A module saved on a ship can be older than either, and a stowed item can have been destroyed.
    /// </summary>
    public void WgRefresh(Entity<DroppableBorgModuleComponent> ent)
    {
        if (!_container.TryGetContainer(ent, ent.Comp.ContainerId, out var items))
        {
            WgFill(ent);
            return;
        }

        WgTopUp(ent, items);

        foreach (var item in items.ContainedEntities)
        {
            WgUpdateWhitelist(ent, item);
        }

        foreach (var held in WgEquippedItems(ent.Owner))
        {
            WgUpdateWhitelist(ent, held);
        }
    }

    private void WgUpdateWhitelist(Entity<DroppableBorgModuleComponent> ent, EntityUid item)
    {
        var placeholder = WgPlaceholder(item);
        if (placeholder == item && !HasComp<HandPlaceholderComponent>(item) && !HasComp<HandPlaceholderRemoveableComponent>(item))
            return;

        var id = CompOrNull<HandPlaceholderComponent>(placeholder)?.Prototype;
        if (ent.Comp.Items.Find(slot => slot.Id == id) is { } hand)
            _placeholder.WgSetWhitelist(placeholder, hand.Whitelist);
    }

    /// <summary>Stows an empty hand for each destroyed item, and a new item for each hand the module never had.</summary>
    private void WgTopUp(Entity<DroppableBorgModuleComponent> ent, BaseContainer items)
    {
        var equipped = WgEquippedItems(ent.Owner);
        if (items.ContainedEntities.Count + equipped.Count >= ent.Comp.Items.Count)
            return;

        // A destroyed item leaves its empty hand waiting in the module.
        var placeholders = _container.EnsureContainer<Container>(ent, ent.Comp.PlaceholderContainerId);
        var waiting = new HashSet<EntityUid>(placeholders.ContainedEntities);
        foreach (var item in items.ContainedEntities)
        {
            waiting.Remove(WgPlaceholder(item));
        }

        foreach (var item in equipped)
        {
            waiting.Remove(WgPlaceholder(item));
        }

        foreach (var placeholder in waiting)
        {
            _container.Insert(placeholder, items, force: true);
        }

        // Any hand still missing was never filled. A placeholder (or equipped item) names the hand it belongs to.
        var filled = new List<EntProtoId?>();
        foreach (var item in items.ContainedEntities)
        {
            filled.Add(CompOrNull<HandPlaceholderComponent>(WgPlaceholder(item))?.Prototype);
        }

        foreach (var item in equipped)
        {
            filled.Add(CompOrNull<HandPlaceholderComponent>(WgPlaceholder(item))?.Prototype);
        }

        foreach (var slot in ent.Comp.Items)
        {
            if (!filled.Remove(slot.Id) && TrySpawnInContainer(slot.Id, ent, ent.Comp.ContainerId, out var item))
                _placeholder.SpawnPlaceholder(placeholders, item.Value, slot.Id, slot.Whitelist);
        }
    }

    /// <summary>The module's items currently equipped in the hands of the chassis holding it.</summary>
    private List<EntityUid> WgEquippedItems(EntityUid module)
    {
        var result = new List<EntityUid>();
        if (!_container.TryGetContainingContainer(module, out var moduleContainer))
            return result;

        var chassis = moduleContainer.Owner;
        if (!TryComp<HandsComponent>(chassis, out var hands))
            return result;

        foreach (var hand in hands.Hands.Values)
        {
            if (hand.HeldEntity is not { } held || TerminatingOrDeleted(held))
                continue;

            if (_placeholder.WgGetPlaceholderSource(held) == module)
                result.Add(held);
        }

        return result;
    }

    /// <summary>The placeholder of a stowed item's hand, or the item itself when it is one: an empty hand.</summary>
    private EntityUid WgPlaceholder(EntityUid item)
    {
        return CompOrNull<HandPlaceholderRemoveableComponent>(item)?.Placeholder ?? item;
    }
}
