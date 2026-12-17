using Unity.Netcode;
using UnityEngine;

namespace Sweep.WorldGen
{
    /// <summary>
    /// Server-authoritative time of day. One full cycle is 60 real minutes: 45 minutes of daylight
    /// (06:00-20:00) and 15 minutes of night (20:00-06:00). The server owns a reference point
    /// (network server time + cycle position) and sends it to clients; everyone then derives the same
    /// time from the synchronised NGO server clock, so no per-frame traffic is needed.
    /// </summary>
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public static class WorldClock
    {
        public const float DaySeconds = 45f * 60f;
        public const float NightSeconds = 15f * 60f;
        public const float CycleSeconds = DaySeconds + NightSeconds;
        public const float Sunrise = 6f;
        public const float Sunset = 20f;
        public const float StartHour = 9f;

        private static double referenceTime;
        private static float referenceCycle = FromHour(StartHour);

        public static double ReferenceTime => referenceTime;
        public static float ReferenceCycle => referenceCycle;

        /// <summary>Seconds into the current cycle (0 = sunrise).</summary>
        public static float Cycle
        {
            get
            {
                double elapsed = Now - referenceTime;
                double cycle = (referenceCycle + elapsed) % CycleSeconds;
                return (float)(cycle < 0 ? cycle + CycleSeconds : cycle);
            }
        }

        /// <summary>Hour of the day, 0..24.</summary>
        public static float Hour => ToHour(Cycle);

        public static bool IsNight => Cycle >= DaySeconds;

        /// <summary>Server: set the clock (e.g. at start or with the admin command). Call BroadcastTime after.</summary>
        public static void ServerSetHour(float hour)
        {
            referenceTime = Now;
            referenceCycle = FromHour(hour);
        }

        /// <summary>Client: take over the server's reference point.</summary>
        public static void Apply(double serverReferenceTime, float cycle)
        {
            referenceTime = serverReferenceTime;
            referenceCycle = Mathf.Repeat(cycle, CycleSeconds);
        }

        public static float ToHour(float cycle)
        {
            cycle = Mathf.Repeat(cycle, CycleSeconds);
            if (cycle < DaySeconds)
            {
                return Sunrise + cycle / DaySeconds * (Sunset - Sunrise);
            }

            return Mathf.Repeat(Sunset + (cycle - DaySeconds) / NightSeconds * (24f - Sunset + Sunrise), 24f);
        }

        public static float FromHour(float hour)
        {
            hour = Mathf.Repeat(hour, 24f);
            if (hour >= Sunrise && hour < Sunset)
            {
                return (hour - Sunrise) / (Sunset - Sunrise) * DaySeconds;
            }

            float intoNight = hour >= Sunset ? hour - Sunset : hour + 24f - Sunset;
            return DaySeconds + intoNight / (24f - Sunset + Sunrise) * NightSeconds;
        }

        public static string Format(float hour)
        {
            int minutes = Mathf.FloorToInt(Mathf.Repeat(hour, 24f) * 60f);
            return (minutes / 60).ToString("00") + ":" + (minutes % 60).ToString("00");
        }

        private static double Now
        {
            get
            {
                NetworkManager manager = NetworkManager.Singleton;
                return manager != null && manager.IsListening ? manager.ServerTime.Time : Time.timeAsDouble;
            }
        }
    }
}
