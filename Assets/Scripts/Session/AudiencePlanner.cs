using System;
using System.Collections.Generic;

namespace StageReadyVR.Session
{
    /// <summary>
    /// Chooses which seats are filled for an audience of a given size. Listeners fill
    /// the front of the room first, as people do, but are spread across that front
    /// part rather than packed into one block. Pure and deterministic, so the same
    /// settings always produce the same room.
    /// </summary>
    public static class AudiencePlanner
    {
        // how much of the room, relative to the audience size, the spread may reach into
        const float SpreadFactor = 1.6f;

        /// <param name="seatDistances">Distance of each seat from the speaker.</param>
        /// <param name="wanted">How many listeners to seat.</param>
        /// <returns>Indices into seatDistances, nearest first, at most one per seat.</returns>
        public static List<int> ChooseSeats(IReadOnlyList<float> seatDistances, int wanted)
        {
            var chosen = new List<int>();
            if (seatDistances == null || seatDistances.Count == 0 || wanted <= 0) return chosen;

            var order = new List<int>(seatDistances.Count);
            for (int i = 0; i < seatDistances.Count; i++) order.Add(i);
            // a stable sort keeps equal distances in scene order, so results never flicker
            order.Sort((a, b) =>
            {
                int byDistance = seatDistances[a].CompareTo(seatDistances[b]);
                return byDistance != 0 ? byDistance : a.CompareTo(b);
            });

            int count = Math.Min(wanted, order.Count);
            int pool = Math.Min(order.Count, Math.Max(count, (int)Math.Ceiling(count * SpreadFactor)));
            if (count == pool)
            {
                chosen.AddRange(order.GetRange(0, count));
                return chosen;
            }

            // evenly spaced picks across the nearest pool seats, always including the nearest
            double step = (double)pool / count;
            for (int i = 0; i < count; i++) chosen.Add(order[(int)Math.Floor(i * step)]);
            return chosen;
        }
    }
}
