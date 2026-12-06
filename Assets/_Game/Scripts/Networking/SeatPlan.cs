using System.Collections.Generic;

namespace SkyForge.Networking
{
    /// <summary>
    /// Who sits in which seat during a co-op drive (kept by the host).
    /// Players get seats in the order the seats were placed (lowest part id first): the host first,
    /// then the others in the order they joined. Players without a free seat watch.
    /// </summary>
    public sealed class SeatPlan
    {
        private readonly List<int> seats = new List<int>();
        private readonly Dictionary<int, ulong> owners = new Dictionary<int, ulong>();

        /// <summary>Seat part id and the player sitting in it.</summary>
        public IEnumerable<KeyValuePair<int, ulong>> Entries => owners;

        /// <summary>Starts a new drive: <paramref name="players"/> fill the seats in order.</summary>
        public void Reset(IReadOnlyList<int> seatIds, IEnumerable<ulong> players)
        {
            seats.Clear();
            seats.AddRange(seatIds);
            seats.Sort();
            owners.Clear();
            foreach (ulong player in players) AddPlayer(player);
        }

        public void Clear()
        {
            seats.Clear();
            owners.Clear();
        }

        /// <summary>The seat a player sits in, or 0.</summary>
        public int SeatOf(ulong player)
        {
            foreach (var pair in owners)
            {
                if (pair.Value == player) return pair.Key;
            }
            return 0;
        }

        public bool TryGetOwner(int seatId, out ulong player) => owners.TryGetValue(seatId, out player);

        /// <summary>Gives a player the first free seat (if they have none yet). Returns their seat, or 0.</summary>
        public int AddPlayer(ulong player)
        {
            int current = SeatOf(player);
            if (current != 0) return current;
            foreach (int seat in seats)
            {
                if (owners.ContainsKey(seat)) continue;
                owners[seat] = player;
                return seat;
            }
            return 0;
        }

        public void RemovePlayer(ulong player)
        {
            int seat = SeatOf(player);
            if (seat != 0) owners.Remove(seat);
        }

        /// <summary>Moves a player to the next free seat (wrapping round). Stays put if every other seat is taken.</summary>
        public int NextSeat(ulong player)
        {
            int current = SeatOf(player);
            if (seats.Count == 0) return 0;
            int start = current == 0 ? -1 : seats.IndexOf(current);
            for (int step = 1; step <= seats.Count; step++)
            {
                int seat = seats[(start + step + seats.Count) % seats.Count];
                if (seat == current) break;
                if (owners.ContainsKey(seat)) continue;
                if (current != 0) owners.Remove(current);
                owners[seat] = player;
                return seat;
            }
            return current;
        }
    }
}
