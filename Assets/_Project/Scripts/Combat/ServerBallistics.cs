using System.Collections.Generic;
using Sweep.Player;
using UnityEngine;

namespace Sweep.Combat
{
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public sealed class ServerBallistics : MonoBehaviour
    {
        private const float HistoryLength = 1f;

        private sealed class Projectile
        {
            public PlayerWeapons Shooter;   // null = geschoten door een bewaker
            public GuardNpc Guard;
            public float DamageScale = 1f;
            public WeaponDefinition Weapon;
            public Vector3 Origin;
            public Vector3 Position;
            public Vector3 Velocity;
            public float Age;
            public float Rewind;
        }

        private struct Sample
        {
            public float Time;
            public Vector3 Position;
            public float Crouch;
            public float Yaw;
            public bool Alive;
        }

        private readonly List<Projectile> projectiles = new List<Projectile>();
        private readonly Dictionary<PlayerHealth, List<Sample>> history = new Dictionary<PlayerHealth, List<Sample>>();
        private readonly List<PlayerHealth> players = new List<PlayerHealth>();
        private int worldMask;

        public static ServerBallistics Instance { get; private set; }

        public static int WorldMask
        {
            get
            {
                int mask = ~0;
                foreach (string layer in new[] { "Player", "Interact", "Viewmodel", "Ignore Raycast" })
                {
                    int index = LayerMask.NameToLayer(layer);
                    if (index >= 0)
                    {
                        mask &= ~(1 << index);
                    }
                }

                return mask;
            }
        }

        private void Awake()
        {
            Instance = this;
            worldMask = WorldMask;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        public void Fire(PlayerWeapons shooter, WeaponDefinition weapon, Vector3 origin, Vector3 direction, float rewind)
        {
            projectiles.Add(new Projectile
            {
                Shooter = shooter,
                Weapon = weapon,
                Origin = origin,
                Position = origin,
                Velocity = direction * weapon.MuzzleVelocity,
                Rewind = rewind
            });
        }

        /// <summary>Kogel van een bewaker: raakt alleen spelers, geen andere bewakers.</summary>
        public void Fire(GuardNpc guard, WeaponDefinition weapon, Vector3 origin, Vector3 direction, float damageScale)
        {
            projectiles.Add(new Projectile
            {
                Guard = guard,
                DamageScale = damageScale,
                Weapon = weapon,
                Origin = origin,
                Position = origin,
                Velocity = direction * weapon.MuzzleVelocity
            });
        }

        private void Update()
        {
            RecordHistory();

            float deltaTime = Time.deltaTime;
            for (int i = projectiles.Count - 1; i >= 0; i--)
            {
                if (Step(projectiles[i], deltaTime))
                {
                    projectiles.RemoveAt(i);
                }
            }
        }

        private void RecordHistory()
        {
            players.Clear();
            players.AddRange(PlayerHealth.All);
            float now = Time.time;

            foreach (PlayerHealth player in players)
            {
                if (!player.IsSpawned)
                {
                    continue;
                }

                if (!history.TryGetValue(player, out List<Sample> samples))
                {
                    samples = new List<Sample>();
                    history[player] = samples;
                }

                PlayerController controller = player.GetComponent<PlayerController>();
                samples.Add(new Sample
                {
                    Time = now,
                    Position = player.transform.position,
                    Crouch = controller != null ? controller.Motor.CrouchBlend : 0f,
                    Yaw = player.transform.eulerAngles.y,
                    Alive = !player.IsDead
                });

                while (samples.Count > 2 && now - samples[0].Time > HistoryLength)
                {
                    samples.RemoveAt(0);
                }
            }

            List<PlayerHealth> removed = null;
            foreach (PlayerHealth key in history.Keys)
            {
                if (key == null || !players.Contains(key))
                {
                    removed ??= new List<PlayerHealth>();
                    removed.Add(key);
                }
            }

            if (removed != null)
            {
                foreach (PlayerHealth key in removed)
                {
                    history.Remove(key);
                }
            }
        }

        private bool Step(Projectile projectile, float deltaTime)
        {
            projectile.Age += deltaTime;
            if (projectile.Age > projectile.Weapon.MaxLifetime || (projectile.Shooter == null && projectile.Guard == null))
            {
                return true;
            }

            projectile.Velocity += Physics.gravity * deltaTime;
            projectile.Velocity *= Mathf.Max(0f, 1f - projectile.Weapon.Drag * deltaTime);
            Vector3 start = projectile.Position;
            Vector3 end = start + projectile.Velocity * deltaTime;
            Vector3 segment = end - start;
            float length = segment.magnitude;
            if (length < 0.0001f)
            {
                return true;
            }

            float worldDistance = float.MaxValue;
            if (Physics.Raycast(start, segment / length, out RaycastHit worldHit, length, worldMask, QueryTriggerInteraction.Ignore))
            {
                worldDistance = worldHit.distance;
            }

            float sampleTime = Time.time - projectile.Rewind;
            PlayerHealth victim = null;
            HitZone victimZone = HitZone.Body;
            float victimDistance = worldDistance;

            foreach (PlayerHealth player in players)
            {
                if (player == null || player.IsDead || (projectile.Shooter != null && player.gameObject == projectile.Shooter.gameObject))
                {
                    continue;
                }

                if (!TrySample(player, sampleTime, out Sample sample) || !sample.Alive)
                {
                    continue;
                }

                if (Hitboxes.Intersect(start, end, sample.Position, sample.Crouch, sample.Yaw, out float fraction, out HitZone zone))
                {
                    float distance = fraction * length;
                    if (distance < victimDistance)
                    {
                        victim = player;
                        victimZone = zone;
                        victimDistance = distance;
                    }
                }
            }

            GuardNpc guardHit = null;
            if (projectile.Shooter != null)
            {
                foreach (GuardNpc guard in GuardNpc.All)
                {
                    if (guard != null && guard.ServerIntersect(start, end, sampleTime, out float fraction, out HitZone zone) && fraction * length < victimDistance)
                    {
                        guardHit = guard;
                        victimZone = zone;
                        victimDistance = fraction * length;
                    }
                }
            }

            if (guardHit != null)
            {
                Vector3 point = start + segment / length * victimDistance;
                float damage = projectile.Weapon.Damage * projectile.Weapon.ZoneMultiplier(victimZone);
                bool killed = guardHit.ServerDamage(damage, projectile.Shooter.Health);
                projectile.Shooter.HitConfirmRpc(killed, victimZone == HitZone.Head, point, damage, (byte)victimZone);
                projectile.Shooter.BloodRpc(point, segment / length);
                return true;
            }

            if (victim != null)
            {
                Vector3 hitPoint = start + segment / length * victimDistance;
                ApplyHit(projectile, victim, victimZone, hitPoint, segment / length);
                return true;
            }

            if (worldDistance < float.MaxValue)
            {
                return true;
            }

            projectile.Position = end;
            return false;
        }

        private void ApplyHit(Projectile projectile, PlayerHealth victim, HitZone zone, Vector3 point, Vector3 direction)
        {
            WeaponDefinition weapon = projectile.Weapon;
            float distance = Vector3.Distance(projectile.Origin, point);
            float damage = weapon.Damage * weapon.ZoneMultiplier(zone) * projectile.DamageScale;
            if (projectile.Shooter == null)
            {
                victim.ServerDamage(damage, null, weapon, zone, distance, GuardNpc.DeathCause);
                WeaponsOf(victim)?.BloodRpc(point, direction);
                return;
            }

            bool killed = victim.ServerDamage(damage, projectile.Shooter, weapon, zone, distance);
            projectile.Shooter.HitConfirmRpc(killed, zone == HitZone.Head, point, damage, (byte)zone);
            projectile.Shooter.BloodRpc(point, direction);
        }

        private static PlayerWeapons WeaponsOf(PlayerHealth player)
        {
            return player.TryGetComponent(out PlayerWeapons weapons) ? weapons : null;
        }

        private bool TrySample(PlayerHealth player, float time, out Sample result)
        {
            result = default;
            if (!history.TryGetValue(player, out List<Sample> samples) || samples.Count == 0)
            {
                return false;
            }

            if (time <= samples[0].Time)
            {
                result = samples[0];
                return true;
            }

            for (int i = samples.Count - 1; i > 0; i--)
            {
                Sample a = samples[i - 1];
                Sample b = samples[i];
                if (time >= a.Time)
                {
                    float span = b.Time - a.Time;
                    float t = span > 0.0001f ? Mathf.Clamp01((time - a.Time) / span) : 1f;
                    result = new Sample
                    {
                        Time = time,
                        Position = Vector3.Lerp(a.Position, b.Position, t),
                        Crouch = Mathf.Lerp(a.Crouch, b.Crouch, t),
                        Yaw = Mathf.LerpAngle(a.Yaw, b.Yaw, t),
                        Alive = a.Alive && b.Alive
                    };
                    return true;
                }
            }

            result = samples[samples.Count - 1];
            return true;
        }
    }
}
