using UnityEngine;

namespace Sweep.Combat
{
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public static class CombatEffects
    {
        private static ParticleSystem particles;
        private static int worldMask;

        public static void SpawnTracer(Vector3 start, Vector3 velocity, float drag, float lifetime)
        {
            WeaponDatabase database = WeaponDatabase.Instance;
            if (database == null || database.TracerMaterial == null)
            {
                return;
            }

            GameObject tracer = new GameObject("Tracer");
            LineRenderer line = tracer.AddComponent<LineRenderer>();
            line.sharedMaterial = database.TracerMaterial;
            line.positionCount = 2;
            // Goed zichtbaar: dikker aan de kop, dun naar de staart (de staart is het begin van de lijn).
            line.startWidth = 0.01f;
            line.endWidth = 0.055f;
            line.numCapVertices = 2;
            line.useWorldSpace = true;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.SetPosition(0, start);
            line.SetPosition(1, start);

            TracerProjectile projectile = tracer.AddComponent<TracerProjectile>();
            projectile.Launch(start, velocity, drag, lifetime);
        }

        public static void Impact(Vector3 point, Vector3 normal)
        {
            // Stofwolkje + vonkjes: zo zie je waar je kogel insloeg.
            Emit(point, normal, new Color(0.55f, 0.5f, 0.42f, 0.9f), 16, 1.4f, 0.09f);
            Emit(point, normal, new Color(1f, 0.8f, 0.35f, 1f), 5, 3f, 0.025f);
            WeaponDatabase database = WeaponDatabase.Instance;
            if (database != null && database.ImpactSound != null)
            {
                AudioSource.PlayClipAtPoint(database.ImpactSound, point, 0.5f);
            }
        }

        public static void Blood(Vector3 point, Vector3 direction)
        {
            Emit(point, -direction, new Color(0.45f, 0.02f, 0.02f, 1f), 14, 1.6f, 0.05f);
        }

        public static int WorldMask
        {
            get
            {
                if (worldMask == 0)
                {
                    worldMask = ServerBallistics.WorldMask;
                }

                return worldMask;
            }
        }

        private static void Emit(Vector3 point, Vector3 normal, Color color, int count, float speed, float size)
        {
            ParticleSystem system = GetParticles();
            if (system == null)
            {
                return;
            }

            ParticleSystem.EmitParams emit = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                emit.position = point + normal * 0.02f;
                emit.velocity = (normal + Random.insideUnitSphere * 0.7f).normalized * Random.Range(speed * 0.4f, speed);
                emit.startColor = color;
                emit.startSize = Random.Range(size * 0.6f, size * 1.4f);
                emit.startLifetime = Random.Range(0.3f, 0.7f);
                system.Emit(emit, 1);
            }
        }

        private static ParticleSystem GetParticles()
        {
            if (particles != null)
            {
                return particles;
            }

            WeaponDatabase database = WeaponDatabase.Instance;
            if (database == null || database.ParticleMaterial == null)
            {
                return null;
            }

            GameObject host = new GameObject("CombatParticles");
            Object.DontDestroyOnLoad(host);
            particles = host.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = particles.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 0.6f;
            main.maxParticles = 600;
            main.startSpeed = 0f;

            ParticleSystem.EmissionModule emission = particles.emission;
            emission.enabled = false;

            ParticleSystem.ShapeModule shape = particles.shape;
            shape.enabled = false;

            ParticleSystem.ColorOverLifetimeModule fade = particles.colorOverLifetime;
            fade.enabled = true;
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;

            ParticleSystemRenderer particleRenderer = host.GetComponent<ParticleSystemRenderer>();
            particleRenderer.sharedMaterial = database.ParticleMaterial;
            particleRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            particleRenderer.receiveShadows = false;
            particles.Play();
            return particles;
        }
    }

    public sealed class TracerProjectile : MonoBehaviour
    {
        private const float TrailLength = 14f;

        private LineRenderer line;
        private Vector3 position;
        private Vector3 velocity;
        private float drag;
        private float remaining;

        public void Launch(Vector3 start, Vector3 startVelocity, float projectileDrag, float lifetime)
        {
            line = GetComponent<LineRenderer>();
            position = start;
            velocity = startVelocity;
            drag = projectileDrag;
            remaining = lifetime;
        }

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            remaining -= deltaTime;
            if (remaining <= 0f)
            {
                Destroy(gameObject);
                return;
            }

            velocity += Physics.gravity * deltaTime;
            velocity *= Mathf.Max(0f, 1f - drag * deltaTime);
            Vector3 next = position + velocity * deltaTime;
            Vector3 segment = next - position;
            float length = segment.magnitude;

            if (length > 0.0001f && Physics.Raycast(position, segment / length, out RaycastHit hit, length, CombatEffects.WorldMask, QueryTriggerInteraction.Ignore))
            {
                CombatEffects.Impact(hit.point, hit.normal);
                Destroy(gameObject);
                return;
            }

            position = next;
            Vector3 tail = position - velocity.normalized * TrailLength;
            line.SetPosition(0, tail);
            line.SetPosition(1, position);
        }
    }
}
