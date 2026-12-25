using System.Linq;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Body.Events;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;

namespace Content.Shared._WG.Wolfmed.Surgery;

/// <summary>
/// Clears the amputation-consequence wound on a stump when a limb is surgically reattached, so a missing
/// limb can be replaced directly instead of requiring a separate stump-repair procedure first.
/// </summary>
public sealed partial class WolfmedAttachmentSystem : EntitySystem
{
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private WoundSystem _wounds = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BodyComponent, BodyPartAttachedEvent>(OnAttached);
    }

    private void OnAttached(Entity<BodyComponent> ent, ref BodyPartAttachedEvent args)
    {
        if (_body.GetParentPartAndSlotOrNull(args.Part.Owner) is not { } placement ||
            !TryComp<WoundHostComponent>(ent, out var host))
            return;

        EntityUid? untagged = null;
        foreach (var wound in _wounds.GetWounds(placement.Parent).ToArray())
        {
            if (wound.Comp.Prototype != host.AmputationConsequenceWound)
                continue;

            if (!TryComp(wound, out WolfmedStumpConsequenceComponent? tag))
            {
                untagged ??= wound.Owner;
                continue;
            }

            if (tag.PartType != args.Part.Comp.PartType ||
                tag.Symmetry != args.Part.Comp.Symmetry ||
                tag.Slot is { } slot && slot != placement.Slot)
                continue;

            // One tagged stump wound belongs to the limb that was just attached; leave the others for the
            // remaining missing limbs.
            _wounds.RemoveWound(wound.Owner);
            return;
        }

        // Older or manually created consequence wounds carry no slot tag; clearing one preserves the old path.
        if (untagged is { } fallback)
            _wounds.RemoveWound(fallback);
    }
}
