using UnityEngine;

namespace Sweep.Combat
{
    /// <summary>Wood and stone chips flying off a hit. One pooled particle system, emitted from where it is needed.</summary>
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public static class GatherEffects
    {
        private static ParticleSystem chips;

        public static void Chips(Vector3 point, Vector3 normal, Color color, int count)
        {
            if (chips == null && !Create())
            {
                return;
            }

            if (normal.sqrMagnitude < 0.01f)
            {
                normal = Vector3.up;
            }

            ParticleSystem.EmitParams emit = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                Vector3 direction = (normal + Random.insideUnitSphere * 0.8f + Vector3.up * 0.4f).normalized;
                emit.position = point + normal * 0.05f;
                emit.velocity = direction * Random.Range(1.5f, 4f);
                emit.startSize3D = new Vector3(Random.Range(0.015f, 0.05f), Random.Range(0.01f, 0.03f), Random.Range(0.015f, 0.05f));
                emit.rotation3D = Random.insideUnitSphere * 180f;
                emit.angularVelocity3D = Random.insideUnitSphere * 600f;
                emit.startLifetime = Random.Range(0.6f, 1.2f);
                float shade = Random.Range(0.75f, 1.15f);
                emit.startColor = new Color(color.r * shade, color.g * shade, color.b * shade, 1f);
                chips.Emit(emit, 1);
            }
        }

        private static bool Create()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Lit");
            if (shader == null)
            {
                return false;
            }

            GameObject host = new GameObject("GatherChips");
            Object.DontDestroyOnLoad(host);
            chips = host.AddComponent<ParticleSystem>();
            chips.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = chips.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 1.4f;
            main.maxParticles = 400;
            main.startSize3D = true;
            main.startRotation3D = true;

            ParticleSystem.EmissionModule emission = chips.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = chips.shape;
            shape.enabled = false;

            ParticleSystem.CollisionModule collision = chips.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.mode = ParticleSystemCollisionMode.Collision3D;
            collision.dampen = 0.6f;
            collision.bounce = 0.2f;
            collision.quality = ParticleSystemCollisionQuality.Low;

            ParticleSystem.SizeOverLifetimeModule size = chips.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.75f, 1f), new Keyframe(1f, 0f)));

            ParticleSystemRenderer renderer = host.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            Material material = new Material(shader);
            material.SetFloat("_Smoothness", 0.1f);
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            chips.Play();
            return true;
        }
    }
}
