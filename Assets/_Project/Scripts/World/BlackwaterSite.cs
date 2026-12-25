using System.Collections;
using System.Collections.Generic;
using System.Text;
using Sweep.Building;
using Sweep.Core;
using Sweep.Items;
using Sweep.Player;
using Unity.Netcode;
using UnityEngine;

namespace Sweep.WorldGen
{
    /// <summary>
    /// Het spel in en om de centrale: de noodgenerator in de bunker geeft een paar minuten stroom. Dan rijdt de goederenlift,
    /// werken de kaartlezers en gaat er een sirene af die het hele gebied hoort. De server beslist alles; clients leiden licht,
    /// geluid en de stand van de lift af uit een paar NetworkVariables. Maten zijn die van het Blender-model (x = oost, y = noord).
    /// </summary>
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public sealed class BlackwaterSite : NetworkBehaviour
    {
        public const string CardKey = "sleutelkaart";
        private const string BuildingName = "bw_hoofdgebouw";

        private const double WarmUp = 8.0;        // aanslaan (gelijk met het geluid)
        private const double PowerTime = 480.0;   // daarna zoveel seconden stroom
        private const double CoolDown = 180.0;
        private const double AlarmTime = 60.0;

        private const double GateTime = 1.6;
        private const double FloorTime = 1.5;
        private const double ArriveTime = 0.4;

        public static readonly float[] Floors = { -4.5f, 0f, 5f, 9.5f, 14f, 18.5f };
        private static readonly Vector2 Cabin = new Vector2(51.475f, 16.5f);

        // Zwaailichten (zelfde plekken als de armaturen in het model).
        private static readonly Vector3[] Beacons =
        {
            new Vector3(30f, -1.2f, 5.4f), new Vector3(22f, -25.5f, -1f), new Vector3(48f, 24f, 3.5f),
            new Vector3(30f, 12.6f, 17.2f), new Vector3(16f, 15.6f, 8.4f), new Vector3(44f, 15.6f, 8.4f)
        };

        // Kapotte kabels die vonken: elektraruimtes, kabeltunnel, turbinehal, bunkergang.
        private static readonly Vector3[] SparkSpots =
        {
            new Vector3(6f, 3.4f, 12.2f), new Vector3(16.5f, 7.3f, 12.2f), new Vector3(29f, 3.2f, 12.2f), new Vector3(52f, 3.4f, 12.2f),
            new Vector3(6f, 28f, -2.3f), new Vector3(30f, 34f, -1.6f), new Vector3(20.5f, 16.2f, 7.4f), new Vector3(12.4f, -24.4f, -1.4f), new Vector3(33.4f, -26.6f, -1.5f)
        };

        private readonly NetworkVariable<double> powerFrom = new NetworkVariable<double>(-1.0);
        private readonly NetworkVariable<double> powerUntil = new NetworkVariable<double>(-1.0);
        private readonly NetworkVariable<byte> cabinFloor = new NetworkVariable<byte>(1);
        private readonly NetworkVariable<byte> liftFrom = new NetworkVariable<byte>(1);
        private readonly NetworkVariable<byte> liftTo = new NetworkVariable<byte>(1);
        private readonly NetworkVariable<double> liftStart = new NetworkVariable<double>(-1.0);

        private readonly DoorLeaf[] gates = new DoorLeaf[6];
        private GameObject cabin;
        private Light cabinLight;
        private Light chimneyLight;
        private Renderer chimneyBulb;
        private Light panelLight;
        private readonly List<Light> beaconLights = new List<Light>();
        private readonly List<Light> consoleLights = new List<Light>();
        private readonly List<Light> sparkLights = new List<Light>();
        private readonly List<ParticleSystem> sparks = new List<ParticleSystem>();
        private readonly List<float> nextSpark = new List<float>();
        private AudioSource engine;
        private AudioSource hum;
        private AudioSource siren;
        private AudioSource liftMotor;
        private AudioSource[] oneShots;
        private int nextOneShot;
        private float nextCreak;
        private bool wasPowered;
        private bool wasStarting;
        private bool wasMoving;
        private double blockedSince = -1.0;

        public static BlackwaterSite Instance { get; private set; }

        private double Now => NetworkManager != null ? NetworkManager.ServerTime.Time : 0.0;
        public bool Starting => IsSpawned && powerFrom.Value > 0.0 && Now < powerFrom.Value;
        public bool Powered => IsSpawned && powerFrom.Value > 0.0 && Now >= powerFrom.Value && Now < powerUntil.Value;
        public bool Cooling => IsSpawned && powerUntil.Value > 0.0 && Now >= powerUntil.Value && Now < powerUntil.Value + CoolDown;
        public bool Alarm => Powered && Now < powerFrom.Value + AlarmTime;
        public bool LiftMoving => IsSpawned && liftStart.Value > 0.0;
        public int CabinFloor => cabinFloor.Value;
        public double SecondsLeft => Powered ? powerUntil.Value - Now : Cooling ? powerUntil.Value + CoolDown - Now : 0.0;

        /// <summary>Modelmaat naar de ruimte van het gebouw (Blender x, y, z wordt Unity -x, z, -y).</summary>
        public static Vector3 Local(float x, float y, float z)
        {
            return new Vector3(-x, z, -y);
        }

        public static Vector3 CabinLocal(int floor)
        {
            return Local(Cabin.x, Cabin.y, Floors[Mathf.Clamp(floor, 0, Floors.Length - 1)]);
        }

        public static string Clock(double seconds)
        {
            int s = Mathf.Max(0, Mathf.CeilToInt((float)seconds));
            return (s / 60) + ":" + (s % 60).ToString("00");
        }

        // ------------------------------------------------------------------ opbouwen (server)

        /// <summary>Server: zet de centrale met zijn bedieningen neer. Zonder Blackwater in de wereld gebeurt er niets.</summary>
        public static void ServerSpawn(GameObject sitePrefab, GameObject devicePrefab, Transform poiRoot)
        {
            if (sitePrefab == null || devicePrefab == null || poiRoot == null || NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer)
            {
                return;
            }

            Transform building = null;
            foreach (Transform child in poiRoot.GetComponentsInChildren<Transform>(true))
            {
                if (child.name.StartsWith(BuildingName) && child.GetComponent<LampGroup>() != null)
                {
                    building = child;
                    break;
                }
            }

            if (building == null)
            {
                return;
            }

            GameObject instance = Instantiate(sitePrefab, building.position, building.rotation);
            instance.GetComponent<NetworkObject>().Spawn(true);

            void Device(BlackwaterDevice.Kind kind, int index, Vector3 local, Vector3 facing)
            {
                GameObject device = Instantiate(devicePrefab, building.TransformPoint(local), building.rotation * Quaternion.LookRotation(facing));
                device.GetComponent<BlackwaterDevice>().ServerSetup(kind, index);
                device.GetComponent<NetworkObject>().Spawn(true);
            }

            Device(BlackwaterDevice.Kind.Generator, 0, Local(38.3f, -16.13f, -4.5f), Vector3.forward);
            for (int i = 0; i < Floors.Length; i++)
            {
                Device(BlackwaterDevice.Kind.Call, i, Local(48.88f, 14.62f, Floors[i] + 1.25f), Vector3.right);
                Device(BlackwaterDevice.Kind.Floor, i, CabinLocal(1) + ButtonOffset(i), Vector3.forward);
            }
        }

        /// <summary>Plek van een verdiepingsknop ten opzichte van de liftkooi (in de ruimte van het gebouw).</summary>
        public static Vector3 ButtonOffset(int index)
        {
            return Local(-1.75f + (index % 2) * 0.2f, 2.09f, 1.18f + (index / 2) * 0.19f);
        }

        // ------------------------------------------------------------------ bediening (server)

        public void ServerStartGenerator(PlayerInventory user)
        {
            if (!IsServer || Starting || Powered)
            {
                return;
            }

            if (Cooling)
            {
                user.ServerMessage("De generator is oververhit. Even wachten.");
                return;
            }

            ServerPower(true, WarmUp);
        }

        private void ServerPower(bool on, double delay)
        {
            if (!on)
            {
                powerUntil.Value = Now;
                return;
            }

            powerFrom.Value = Now + delay;
            powerUntil.Value = Now + delay + PowerTime;
            StartCoroutine(Announce(delay));
        }

        private IEnumerator Announce(double delay)
        {
            yield return new WaitForSeconds((float)delay);
            if (!Powered)
            {
                yield break;
            }

            foreach (PlayerInventory player in FindObjectsByType<PlayerInventory>(FindObjectsInactive.Exclude))
            {
                player.ServerMessage("Blackwater heeft weer stroom. Dat heeft iedereen gehoord.");
            }
        }

        public void ServerCallLift(PlayerInventory user, int floor)
        {
            if (!IsServer || floor < 0 || floor >= Floors.Length)
            {
                return;
            }

            if (!Powered)
            {
                user?.ServerMessage("Geen stroom. Start de generator in de bunker.");
                return;
            }

            if (LiftMoving)
            {
                user?.ServerMessage("De lift is onderweg.");
                return;
            }

            if (floor == cabinFloor.Value)
            {
                return;
            }

            liftFrom.Value = cabinFloor.Value;
            liftTo.Value = (byte)floor;
            blockedSince = -1.0;
            liftStart.Value = Now;
        }

        private bool InCabin(Vector3 world, int floor)
        {
            Vector3 p = transform.InverseTransformPoint(world) - CabinLocal(floor);
            return Mathf.Abs(p.x) < 2.3f && Mathf.Abs(p.z) < 2.3f && p.y > -0.4f && p.y < 2.6f;
        }

        private void ServerLift()
        {
            if (!LiftMoving)
            {
                return;
            }

            double t = Now - liftStart.Value;
            int from = liftFrom.Value;
            int to = liftTo.Value;
            DoorLeaf gate = gates[from];
            if (cabinFloor.Value == from && t > GateTime * 0.7 && gate != null && gate.Progress > 0.02f)
            {
                // Iemand staat in het hek: wachten, en na een paar tellen gaat het weer open.
                if (blockedSince < 0.0)
                {
                    blockedSince = Now;
                }

                if (Now - blockedSince > 4.0)
                {
                    liftStart.Value = -1.0;
                }
                else
                {
                    liftStart.Value = Now - GateTime * 0.7;
                }

                return;
            }

            double travel = FloorTime * Mathf.Abs(to - from);
            if (cabinFloor.Value == from && t >= GateTime + travel * 0.5)
            {
                Vector3 shift = transform.TransformVector(CabinLocal(to) - CabinLocal(from));
                foreach (PlayerController player in FindObjectsByType<PlayerController>(FindObjectsInactive.Exclude))
                {
                    if (InCabin(player.transform.position, from))
                    {
                        player.ServerTeleport(player.transform.position + shift + Vector3.up * 0.03f);
                    }
                }

                cabinFloor.Value = (byte)to;
                MoveCabin();
                Physics.SyncTransforms();
            }

            if (t >= GateTime + travel + ArriveTime)
            {
                liftStart.Value = -1.0;
            }
        }

        // ------------------------------------------------------------------ netwerk

        public override void OnNetworkSpawn()
        {
            Instance = this;
            BuildLift();
            BuildEffects();
            cabinFloor.OnValueChanged += OnCabinFloor;
            MoveCabin();
        }

        public override void OnNetworkDespawn()
        {
            cabinFloor.OnValueChanged -= OnCabinFloor;
            LampGroup.Powered = false;
            LampGroup.Surge = false;
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void OnCabinFloor(byte previous, byte current)
        {
            MoveCabin();
        }

        private void MoveCabin()
        {
            if (cabin != null)
            {
                cabin.transform.localPosition = CabinLocal(cabinFloor.Value);
            }
        }

        public static GameObject KitPiece(string piece)
        {
            SweepWorld world = SweepWorld.Instance;
            PoiKit kit = world != null && world.Settings != null ? world.Settings.PoiKit : null;
            PoiPiece found = kit != null ? kit.Find(piece) : null;
            if (found == null || found.Prefab == null)
            {
                Debug.LogWarning("[Sweep] Stuk '" + piece + "' staat niet in de POI-kit.");
                return null;
            }

            return found.Prefab;
        }

        private static Material glowSource;
        private static readonly Dictionary<Color, Material> glows = new Dictionary<Color, Material>();

        /// <summary>Lichtgevend materiaal in een eigen kleur (lampjes op kaartlezers, vonken).</summary>
        public static Material Glow(Color color, float strength)
        {
            Color key = color * strength;
            if (glows.TryGetValue(key, out Material known) && known != null)
            {
                return known;
            }

            if (glowSource == null)
            {
                GameObject panel = KitPiece("bw_liftpaneel");
                if (panel != null)
                {
                    foreach (Renderer renderer in panel.GetComponentsInChildren<Renderer>(true))
                    {
                        foreach (Material material in renderer.sharedMaterials)
                        {
                            if (material != null && material.name.Contains("laag"))
                            {
                                glowSource = material;
                            }
                        }
                    }
                }
            }

            if (glowSource == null)
            {
                return null;
            }

            Material made = new Material(glowSource) { name = "bw_glow" };
            made.EnableKeyword("_EMISSION");
            made.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            made.SetColor("_BaseColor", color);
            made.SetColor("_EmissionColor", key);
            glows[key] = made;
            return made;
        }

        private void BuildLift()
        {
            GameObject cabinPrefab = KitPiece("bw_liftkooi");
            if (cabinPrefab != null)
            {
                cabin = Instantiate(cabinPrefab, transform, false);
                cabin.name = "Liftkooi";
                GameObject lampObject = new GameObject("Lamp");
                lampObject.transform.SetParent(cabin.transform, false);
                lampObject.transform.localPosition = new Vector3(0f, 2.55f, 0f);
                cabinLight = MakeLight(lampObject, LightType.Point, new Color(1f, 0.9f, 0.72f), 5.5f, 4f);
            }

            GameObject gatePrefab = KitPiece("bw_deur_rol_284x298");
            for (int i = 0; gatePrefab != null && i < Floors.Length; i++)
            {
                GameObject gate = Instantiate(gatePrefab, transform, false);
                gate.name = "Lifthek_" + i;
                gate.transform.localPosition = Local(49f, 15.08f, Floors[i] + 2.98f);
                gate.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
                DoorLeaf leaf = gate.GetComponent<DoorLeaf>();
                if (leaf == null)
                {
                    leaf = gate.AddComponent<DoorLeaf>();
                }

                leaf.Mode = DoorLeaf.Motion.Roll;
                leaf.Speed = 0.85f;
                gates[i] = leaf;
            }
        }

        private static Light MakeLight(GameObject host, LightType type, Color color, float range, float intensity)
        {
            Light light = host.AddComponent<Light>();
            light.type = type;
            light.color = color;
            light.range = range;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
            return light;
        }

        private Light PointAt(string name, Vector3 model, Color color, float range, float intensity)
        {
            GameObject host = new GameObject(name);
            host.transform.SetParent(transform, false);
            host.transform.localPosition = Local(model.x, model.y, model.z);
            Light light = MakeLight(host, LightType.Point, color, range, intensity);
            light.enabled = false;
            return light;
        }

        private AudioSource Sound(string name, Vector3 model, string clip, float near, float far, bool loop)
        {
            GameObject host = new GameObject(name);
            host.transform.SetParent(transform, false);
            host.transform.localPosition = Local(model.x, model.y, model.z);
            AudioSource source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = near;
            source.maxDistance = far;
            source.clip = clip != null ? Clip(clip) : null;
            return source;
        }

        private static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();

        private static AudioClip Clip(string name)
        {
            if (!clips.TryGetValue(name, out AudioClip clip) || clip == null)
            {
                clip = Resources.Load<AudioClip>("Sweep/Blackwater/" + name);
                clips[name] = clip;
                if (clip == null)
                {
                    Debug.LogWarning("[Sweep] Geluid ontbreekt: " + name);
                }
            }

            return clip;
        }

        /// <summary>Eenmalig geluid op een plek in de wereld.</summary>
        public void Play(string clip, Vector3 world, float volume, float far)
        {
            AudioClip sound = Clip(clip);
            if (sound == null || oneShots == null)
            {
                return;
            }

            AudioSource source = oneShots[nextOneShot];
            nextOneShot = (nextOneShot + 1) % oneShots.Length;
            source.transform.position = world;
            source.maxDistance = far;
            source.pitch = Random.Range(0.93f, 1.07f);
            source.PlayOneShot(sound, volume * SweepSounds.EffectsLevel);
        }

        private void BuildEffects()
        {
            engine = Sound("Generator", new Vector3(41f, -19f, -3.8f), "generator_loop", 2.5f, 42f, true);
            hum = Sound("Turbines", new Vector3(30f, 25f, 2f), "generator_loop", 6f, 60f, true);
            siren = Sound("Sirene", new Vector3(30f, 30f, 30f), "sirene", 60f, 1300f, true);
            liftMotor = Sound("Liftmotor", new Vector3(Cabin.x, Cabin.y, 0f), "lift_loop", 2f, 30f, true);
            oneShots = new AudioSource[6];
            for (int i = 0; i < oneShots.Length; i++)
            {
                oneShots[i] = Sound("Geluid", Vector3.zero, null, 2f, 40f, false);
            }

            foreach (Vector3 spot in Beacons)
            {
                Light light = PointAt("Zwaailicht", spot, new Color(1f, 0.08f, 0.04f), 26f, 130f);
                light.type = LightType.Spot;
                light.spotAngle = 115f;
                light.innerSpotAngle = 30f;
                beaconLights.Add(light);
            }

            foreach (Vector3 spot in new[] { new Vector3(24f, 6f, 15.7f), new Vector3(30f, 9f, 15.9f), new Vector3(36f, 6f, 15.7f) })
            {
                consoleLights.Add(PointAt("Schermlicht", spot, new Color(0.35f, 0.95f, 0.8f), 6f, 5f));
            }

            panelLight = PointAt("Paneellamp", new Vector3(38.3f, -17.1f, -2.75f), new Color(0.45f, 1f, 0.5f), 2.2f, 0.22f);
            chimneyLight = PointAt("Schoorsteenlicht", new Vector3(30f, 50f, 54.6f), new Color(1f, 0.1f, 0.05f), 45f, 220f);
            GameObject bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(bulb.GetComponent<Collider>());
            bulb.transform.SetParent(chimneyLight.transform, false);
            bulb.transform.localScale = Vector3.one * 1.1f;
            chimneyBulb = bulb.GetComponent<Renderer>();
            chimneyBulb.sharedMaterial = Glow(new Color(1f, 0.08f, 0.04f), 14f);
            chimneyBulb.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            chimneyBulb.enabled = false;

            foreach (Vector3 spot in SparkSpots)
            {
                Light flash = PointAt("Vonken", spot, new Color(0.65f, 0.82f, 1f), 7f, 26f);
                sparkLights.Add(flash);
                sparks.Add(SparkSystem(flash.gameObject));
                nextSpark.Add(Time.time + Random.Range(1f, 9f));
            }

            nextCreak = Time.time + 6f;
        }

        private static ParticleSystem SparkSystem(GameObject host)
        {
            ParticleSystem system = host.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = system.main;
            main.playOnAwake = false;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.008f, 0.022f);
            main.gravityModifier = 1.1f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 80;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.04f;
            ParticleSystem.CollisionModule collision = system.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.quality = ParticleSystemCollisionQuality.Low;
            collision.bounce = 0.35f;
            collision.dampen = 0.4f;
            ParticleSystemRenderer view = host.GetComponent<ParticleSystemRenderer>();
            view.renderMode = ParticleSystemRenderMode.Stretch;
            view.velocityScale = 0.035f;
            view.lengthScale = 1.5f;
            view.sharedMaterial = Glow(new Color(1f, 0.75f, 0.4f), 16f);
            view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return system;
        }

        // ------------------------------------------------------------------ elk beeld

        private void Update()
        {
            if (!IsSpawned)
            {
                return;
            }

            if (IsServer)
            {
                ServerLift();
            }

            bool powered = Powered;
            bool starting = Starting;
            bool moving = LiftMoving;
            for (int i = 0; i < gates.Length; i++)
            {
                bool open = !moving && i == cabinFloor.Value;
                if (gates[i] != null && gates[i].IsOpen != open)
                {
                    gates[i].SetOpen(open);
                }
            }

            LampGroup.Powered = powered;
            LampGroup.Surge = starting && Now > powerFrom.Value - 5.0;
            float level = SweepSounds.EffectsLevel;
            if (starting && !wasStarting)
            {
                Play("generator_start", engine.transform.position, 1f, 60f);
            }

            if (wasPowered && !powered)
            {
                Play("stroom_uit", engine.transform.position, 1f, 60f);
                Play("dreun_2", hum.transform.position, 1f, 120f);
            }

            Loop(engine, powered, 0.9f * level);
            Loop(hum, powered, 0.4f * level);
            Loop(siren, powered && Now < powerFrom.Value + 46.0, level);
            if (hum.isPlaying)
            {
                hum.pitch = 0.5f;
            }

            Vector3 cabinPosition = transform.TransformPoint(CabinLocal(cabinFloor.Value) + Vector3.up);
            if (moving != wasMoving)
            {
                Play("lift_hek", cabinPosition, 0.9f, 30f);
                if (!moving)
                {
                    Play("lift_bel", cabinPosition, 0.7f, 35f);
                }
            }

            liftMotor.transform.position = cabinPosition;
            Loop(liftMotor, moving && Now - liftStart.Value > GateTime * 0.8, 0.8f * level);
            wasPowered = powered;
            wasStarting = starting;
            wasMoving = moving;

            Camera view = Camera.main;
            if (view == null)
            {
                return;
            }

            Vector3 eye = view.transform.position;
            Lights(eye, powered, starting, moving);
            Atmosphere(eye, powered);
        }

        private static void Loop(AudioSource source, bool on, float volume)
        {
            source.volume = Mathf.MoveTowards(source.volume, on ? volume : 0f, Time.deltaTime * 1.5f);
            if (on && !source.isPlaying && source.clip != null)
            {
                source.volume = 0f;
                source.Play();
            }
            else if (!on && source.isPlaying && source.volume <= 0f)
            {
                source.Stop();
            }
        }

        private void Lights(Vector3 eye, bool powered, bool starting, bool moving)
        {
            float time = Time.time;
            if (cabinLight != null)
            {
                // Onderweg hapert de lamp; zonder stroom brandt alleen de noodverlichting.
                float flicker = moving ? Mathf.PerlinNoise(time * 11f, 3f) > 0.36f ? 1f : 0.15f : 1f;
                cabinLight.intensity = (powered ? 4f : 0.9f) * flicker;
                cabinLight.color = powered ? new Color(1f, 0.9f, 0.72f) : new Color(1f, 0.35f, 0.2f);
            }

            bool alarm = Alarm;
            for (int i = 0; i < beaconLights.Count; i++)
            {
                Light light = beaconLights[i];
                bool on = alarm && (light.transform.position - eye).sqrMagnitude < 90f * 90f;
                light.enabled = on;
                if (on)
                {
                    light.transform.localRotation = Quaternion.Euler(18f, time * 210f + i * 70f, 0f);
                }
            }

            foreach (Light light in consoleLights)
            {
                bool on = powered && (light.transform.position - eye).sqrMagnitude < 45f * 45f;
                light.enabled = on;
                if (on)
                {
                    light.intensity = 4.2f + Mathf.PerlinNoise(time * 7f, light.transform.position.x) * 1.6f;
                }
            }

            panelLight.enabled = powered || (starting && Mathf.Repeat(time, 0.5f) < 0.25f);
            bool blink = powered && Mathf.Repeat(time, 2f) < 0.9f;
            chimneyLight.enabled = blink;
            chimneyBulb.enabled = blink;
        }

        private void Atmosphere(Vector3 eye, bool powered)
        {
            for (int i = 0; i < sparks.Count; i++)
            {
                Light flash = sparkLights[i];
                if (flash.enabled)
                {
                    flash.intensity = Random.Range(4f, 30f);
                    if (Time.time > nextSpark[i])
                    {
                        flash.enabled = false;
                        nextSpark[i] = Time.time + (powered ? Random.Range(1.5f, 7f) : Random.Range(6f, 22f));
                    }
                }
                else if (Time.time > nextSpark[i])
                {
                    if ((flash.transform.position - eye).sqrMagnitude > 32f * 32f)
                    {
                        nextSpark[i] = Time.time + 2f;
                        continue;
                    }

                    flash.enabled = true;
                    nextSpark[i] = Time.time + Random.Range(0.08f, 0.32f);
                    sparks[i].Emit(Random.Range(14, 34));
                    Play(Random.value < 0.5f ? "vonk_1" : "vonk_2", flash.transform.position, 0.8f, 28f);
                }
            }

            if (Time.time < nextCreak)
            {
                return;
            }

            Vector3 local = transform.InverseTransformPoint(eye);
            float x = -local.x;
            float y = -local.z;
            if (x < -12f || x > 62f || y < -38f || y > 38f || local.y > 24f)
            {
                nextCreak = Time.time + 3f;
                return;
            }

            nextCreak = Time.time + Random.Range(5f, 15f);
            bool below = local.y < -0.4f;
            float roll = Random.value;
            string sound = roll < (below ? 0.55f : 0.15f) ? "druppel_" + Random.Range(1, 3)
                : roll < 0.8f ? "kraak_" + Random.Range(1, 4) : "dreun_" + Random.Range(1, 3);
            Vector2 around = Random.insideUnitCircle.normalized * Random.Range(7f, 17f);
            Play(sound, eye + new Vector3(around.x, Random.Range(-1f, 3f), around.y), sound[0] == 'd' && sound[1] == 'r' && sound[2] == 'u' ? 0.5f : 0.6f, 38f);
        }

        // ------------------------------------------------------------------ testhulp

        /// <summary>Admin: 'bw aan', 'bw uit', 'bw lift 0-5' of 'bw test'. Geeft de regel terug die de speler ziet.</summary>
        public string ServerCommand(PlayerController self, string[] args, System.Action<string> reply)
        {
            string action = args.Length > 0 ? args[0].ToLowerInvariant() : "";
            if (action == "aan")
            {
                ServerPower(true, args.Length > 1 ? WarmUp : 0.1);
                return "Stroom aan.";
            }

            if (action == "uit")
            {
                ServerPower(false, 0.0);
                powerUntil.Value = Now - CoolDown;
                return "Stroom uit.";
            }

            if (action == "lift" && args.Length > 1 && int.TryParse(args[1], out int floor))
            {
                ServerCallLift(self.GetComponent<PlayerInventory>(), floor);
                return "Lift naar " + floor + ".";
            }

            if (action == "wacht")
            {
                return BlackwaterGuards.Instance != null ? BlackwaterGuards.Instance.ServerCommand(self, args, reply) : "Geen bewakers in deze wereld.";
            }

            if (action == "test")
            {
                StartCoroutine(Test(self, reply));
                return "Blackwater-test loopt...";
            }

            return "Stroom: " + (Powered ? "aan, nog " + Clock(SecondsLeft) : Starting ? "start op" : "uit") + ", lift op " + cabinFloor.Value
                + ". Gebruik: bw aan | uit | lift <0-5> | test | wacht [test|blind|nieuw|naar <0-7>]";
        }

        private IEnumerator Test(PlayerController self, System.Action<string> reply)
        {
            StringBuilder report = new StringBuilder();
            PlayerInventory inventory = self.GetComponent<PlayerInventory>();
            int good = 0;
            int bad = 0;
            void Check(string what, bool ok)
            {
                good += ok ? 1 : 0;
                bad += ok ? 0 : 1;
                report.Append(ok ? "\n  OK    " : "\n  FOUT  ").Append(what);
            }

            ItemDefinition card = ItemDatabase.Find(CardKey);
            Check("sleutelkaart bestaat", card != null);
            List<WorldDoor> locked = WorldDoor.ServerAll().FindAll(d => d.Lock != WorldDoor.LockKind.None);
            Check("deuren op slot: " + locked.Count + " (verwacht 4)", locked.Count == 4);

            powerUntil.Value = Now - CoolDown;
            yield return new WaitForSeconds(0.3f);
            int before = cabinFloor.Value;
            ServerCallLift(inventory, before == 0 ? 1 : 0);
            Check("lift weigert zonder stroom", !LiftMoving);
            int cards = card != null ? inventory.CountItem(card.Id) : 0;
            if (card != null)
            {
                inventory.ServerAdd(card.Create(1));
            }

            foreach (WorldDoor door in locked)
            {
                self.ServerTeleport(door.OutsideOfLock());
                yield return new WaitForSeconds(0.4f);
                door.ServerInteract(inventory);
                Check(door.Lock + "-deur dicht zonder stroom", !door.IsOpen);
            }

            ServerPower(true, 0.1);
            yield return new WaitForSeconds(0.5f);
            Check("stroom aan", Powered);
            foreach (WorldDoor door in locked)
            {
                if (card != null && inventory.CountItem(card.Id) == 0)
                {
                    inventory.ServerAdd(card.Create(1));
                }

                int had = card != null ? inventory.CountItem(card.Id) : 0;
                self.ServerTeleport(door.OutsideOfLock());
                yield return new WaitForSeconds(0.4f);
                door.ServerInteract(inventory);
                yield return new WaitForSeconds(0.2f);
                bool wants = door.Lock == WorldDoor.LockKind.Card;
                Check(door.Lock + "-deur " + (wants ? "open met kaart, kaart verbruikt" : "blijft dicht van buiten"),
                    door.IsOpen == wants && (!wants || inventory.CountItem(card.Id) == had - 1));
                door.ServerSetOpen(false);
                yield return new WaitForSeconds(0.8f);
                self.ServerTeleport(door.InsideOfLock());
                yield return new WaitForSeconds(0.4f);
                door.ServerInteract(inventory);
                Check(door.Lock + "-deur open van binnenuit", door.IsOpen);
                door.ServerSetOpen(false);
            }

            foreach (int floor in new[] { 0, 5, 1, 3, 2, 4, 1 })
            {
                self.ServerTeleport(transform.TransformPoint(CabinLocal(cabinFloor.Value) + Vector3.up * 0.15f));
                yield return new WaitForSeconds(0.8f);
                float started = Time.time;
                int from = cabinFloor.Value;
                ServerCallLift(inventory, floor);
                while (LiftMoving && Time.time - started < 25f)
                {
                    yield return null;
                }

                float took = Time.time - started;
                yield return new WaitForSeconds(1.6f);
                float height = transform.InverseTransformPoint(self.transform.position).y - Floors[floor];
                bool gateOpen = gates[floor] != null && gates[floor].Progress > 0.95f;
                Check("lift " + from + " > " + floor + " in " + took.ToString("0.0") + " s, speler " + height.ToString("0.00") + " m boven de vloer, hek " + (gateOpen ? "open" : "dicht"),
                    cabinFloor.Value == floor && InCabin(self.transform.position, floor) && Mathf.Abs(height) < 0.25f && gateOpen);
            }

            if (card != null)
            {
                int extra = inventory.CountItem(card.Id) - cards;
                if (extra > 0)
                {
                    inventory.ServerRemove(card.Id, extra);
                }
            }

            reply("Blackwater-test klaar: " + good + "/" + (good + bad) + " OK" + report);
        }
    }
}
