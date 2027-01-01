using MHK.Powerups;

namespace MHK.Online
{
    public sealed partial class OnlineRace
    {
        internal void RestoreInventory(int slot, string powerupId, int charges, uint usableAtTick, uint lastPickup,
            uint inventoryRevision, uint lastUseId)
        {
            if (Current == this)
                OnlineItems.RestoreInventory(slot, powerupId, charges, usableAtTick, lastPickup, inventoryRevision, lastUseId);
        }

        internal void RestoreBox(int boxId, uint freeAtTick)
        {
            if (Current == this) OnlineItems.RestoreBox(boxId, freeAtTick);
        }
    }
}
