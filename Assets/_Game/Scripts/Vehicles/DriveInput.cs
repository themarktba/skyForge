namespace SkyForge.Vehicles
{
    /// <summary>
    /// Everything a driver presses, at one moment. Read from your own keyboard, or (in co-op) sent by
    /// another player to the host, who runs the physics.
    /// </summary>
    public struct DriveInput
    {
        /// <summary>Most part keys one machine can send (one bit each).</summary>
        public const int MaxKeys = 64;

        /// <summary>-1..1: W / S.</summary>
        public float Throttle;
        /// <summary>-1..1: A / D (-1 = left).</summary>
        public float Steer;
        /// <summary>0..1: Space.</summary>
        public float Brake;
        /// <summary>Goes up by one each time R (flip upright) is pressed. A counter, not a "pressed now" flag,
        /// so a press can't get lost between two network messages.</summary>
        public byte ResetCount;
        /// <summary>The part keys (thrusters, hinges, flaps...), one bit per key in the order the machine made them.</summary>
        public ulong Keys;

        public bool IsKeyDown(int slot) => slot >= 0 && slot < MaxKeys && (Keys & (1UL << slot)) != 0;

        public void SetKey(int slot, bool down)
        {
            if (slot < 0 || slot >= MaxKeys) return;
            if (down) Keys |= 1UL << slot;
            else Keys &= ~(1UL << slot);
        }
    }
}
