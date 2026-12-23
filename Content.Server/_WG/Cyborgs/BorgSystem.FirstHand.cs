using System.Linq;
using Content.Shared.Hands.Components;
using Content.Shared.Silicons.Borgs.Components;

namespace Content.Server.Silicons.Borgs;

public sealed partial class BorgSystem
{
    /// <summary>
    /// Starts a selected module on its first tray item. Unlike the old per-module hands, every module now shares
    /// the cyborg's three module slots, so selecting a module only fills one free slot if it has none yet.
    /// </summary>
    private void WgSelectFirstTool(EntityUid chassis, EntityUid module)
    {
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

            _hands.TrySetActiveHand(chassis, WgSlotHandName(i), hands);
            return;
        }

        var entry = tray.Entries.FirstOrDefault(e => e.Module == module);
        if (entry == null)
            return;

        TrySelectTrayItem(chassis, entry.Module, entry.Index, entry.Droppable, entry.Item);
    }
}
