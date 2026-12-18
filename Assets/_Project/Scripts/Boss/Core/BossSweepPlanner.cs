using UnityEngine;

namespace PayDue
{
    /// <summary>Rencana satu laser menyapu: sudut awal (derajat) dan arah putar (+1 berlawanan jarum jam, -1 searah).</summary>
    public readonly struct SweepPlan
    {
        public readonly float StartAngle;
        public readonly int Direction;

        public SweepPlan(float startAngle, int direction)
        {
            StartAngle = startAngle;
            Direction = direction;
        }

        /// <summary>Sudut sinar pada progres t (0..1) untuk sapuan selebar sweepAngle.</summary>
        public float AngleAt(float t, float sweepAngle) => StartAngle + Direction * sweepAngle * t;
    }

    /// <summary>
    /// Memilih arah laser menyapu supaya pemain selalu punya jalan kabur.
    /// Sapuan tetap melewati posisi pemain (pemain di tengah sapuan). Dari dua arah putar,
    /// dipilih arah yang gerak sinarnya di posisi pemain menuju ruang kosong terluas,
    /// diukur sebagai jarak pemain ke dinding arena searah gerak sinar. Seri -> berlawanan jarum jam.
    /// </summary>
    public static class BossSweepPlanner
    {
        public static SweepPlan Plan(Vector2 origin, Vector2 player, Rect arena, float sweepAngle)
        {
            Vector2 toPlayer = player - origin;
            if (toPlayer.sqrMagnitude < 1e-6f) toPlayer = Vector2.down;
            float playerAngle = Mathf.Atan2(toPlayer.y, toPlayer.x) * Mathf.Rad2Deg;

            // Gerak sinar di posisi pemain = tegak lurus garis mulut->pemain.
            Vector2 radial = toPlayer.normalized;
            Vector2 ccw = new Vector2(-radial.y, radial.x);
            float roomCcw = DistanceToWall(player, ccw, arena);
            float roomCw = DistanceToWall(player, -ccw, arena);

            int direction = roomCw > roomCcw ? -1 : 1;
            return new SweepPlan(playerAngle - direction * sweepAngle * 0.5f, direction);
        }

        /// <summary>Jarak dari p (di dalam arena) ke tepi arena sepanjang dir (vektor satuan).</summary>
        private static float DistanceToWall(Vector2 p, Vector2 dir, Rect arena)
        {
            float best = float.PositiveInfinity;
            if (dir.x > 1e-5f) best = Mathf.Min(best, (arena.xMax - p.x) / dir.x);
            else if (dir.x < -1e-5f) best = Mathf.Min(best, (arena.xMin - p.x) / dir.x);
            if (dir.y > 1e-5f) best = Mathf.Min(best, (arena.yMax - p.y) / dir.y);
            else if (dir.y < -1e-5f) best = Mathf.Min(best, (arena.yMin - p.y) / dir.y);
            return Mathf.Max(0f, best);
        }
    }
}
