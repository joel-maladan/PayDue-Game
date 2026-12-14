using System.Collections;
using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Waktu khusus boss: boss dan serangannya TIDAK ikut melambat saat Acep membidik slow-mo
    /// (keputusan desain: slow-mo membantu membidik, bukan cara curang menghindar).
    /// Boss tetap berhenti saat Time.timeScale = 0 (pause dan hit-stop).
    /// </summary>
    public static class BossTime
    {
        /// <summary>Batas delta supaya lonjakan frame (load, breakpoint) tidak melompatkan serangan.</summary>
        private const float MaxDelta = 0.1f;

        /// <summary>0 saat game berhenti (pause/hit-stop), selain itu 1 walau sedang slow-mo.</summary>
        public static float Scale => Time.timeScale <= 0.0001f ? 0f : 1f;

        /// <summary>Pengganti Time.deltaTime untuk semua sistem boss.</summary>
        public static float Delta => Mathf.Min(Time.unscaledDeltaTime, MaxDelta) * Scale;

        /// <summary>Pengganti WaitForSeconds yang memakai waktu boss.</summary>
        public static IEnumerator Wait(float seconds)
        {
            for (float t = 0f; t < seconds; t += Delta) yield return null;
        }
    }

    /// <summary>
    /// Hit-stop: membekukan game sesaat (Time.timeScale = 0) supaya pukulan terasa berat.
    /// Diterapkan oleh HarpoonSystem, satu-satunya pemilik Time.timeScale di game ini.
    /// </summary>
    public static class HitStop
    {
        private static float until = -1f;

        public static bool IsActive => Time.unscaledTime < until;

        /// <summary>Bekukan game selama <paramref name="seconds"/> detik (waktu nyata). Hit-stop yang tumpang tindih tidak ditambah, diambil yang terlama.</summary>
        public static void Trigger(float seconds)
        {
            if (seconds <= 0f) return;
            until = Mathf.Max(until, Time.unscaledTime + seconds);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => until = -1f;
    }
}
