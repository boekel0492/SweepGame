using System.Collections;
using System.Collections.Generic;
using System.Text;
using Sweep.Building;
using Sweep.Combat;
using Sweep.Items;
using Sweep.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace Sweep.WorldGen
{
    /// <summary>
    /// Alleen op de server: posten van de bewakers van Blackwater. Zet ze neer, vult ze na een tijd aan en stuurt ze op het
    /// alarm af. Het navmesh is vooraf in de editor gebakken (PoiKitBuilder) en wordt hier op de plek van het gebouw gezet.
    /// </summary>
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public sealed class BlackwaterGuards : MonoBehaviour
    {
        private const float RespawnTime = 600f;
        private const float RespawnClear = 60f;

        private sealed class Post
        {
            public string Name;
            public Vector3[] Points;       // modelmaten
            public bool Card;
            public bool Stays;             // blijft op zijn post als het alarm gaat
            public Vector3[] Route;        // wereld, op het navmesh
            public GuardNpc Guard;
            public float RespawnAt;
        }

        // Punten in modelmaten (x = oost, y = noord, z = hoogte), zelfde stelsel als BlackwaterSite.Local.
        private static readonly Post[] Layout =
        {
            new Post { Name = "Voorterrein", Points = new[] { P(30, -6, 0), P(49, -8, 0), P(40, -40, 0), P(14, -40, 0), P(8, -8, 0) } },
            new Post { Name = "Achterterrein", Points = new[] { P(-6, 19, 0), P(-6, 31, 0), P(12.5f, 41, 0), P(30, 44, 0), P(47.5f, 41, 0) } },
            new Post { Name = "Begane grond", Points = new[] { P(30, 5, 0), P(15, 12.2f, 0), P(4, 5, 0), P(45, 12.2f, 0), P(49, 5, 0) } },
            new Post { Name = "Turbinehal", Points = new[] { P(30, 16.5f, 0), P(16, 31, 0), P(30, 34.5f, 0), P(44.5f, 31, 0), P(12.5f, 24, 0) } },
            new Post { Name = "Tweede", Points = new[] { P(24, 12.2f, 5), P(7, 5, 5), P(24, 5, 5), P(47.5f, 25, 5), P(53, 5, 5) } },
            new Post { Name = "Controlekamer", Points = new[] { P(30, 5, 14), P(13, 12.2f, 14), P(5, 31, 14), P(47, 12.2f, 14), P(47.5f, 28, 14) }, Card = true, Stays = true },
            new Post { Name = "Bunker", Points = new[] { P(22, -25.5f, -4.5f), P(6, -25.5f, -4.5f), P(23, -31, -4.5f), P(25.5f, -10, -4.5f), P(40, -25.5f, -4.5f) } },
            new Post { Name = "Kelder", Points = new[] { P(30, 12.2f, -4.5f), P(12.5f, 24, -4.5f), P(30, 33.5f, -4.5f), P(47.5f, 24, -4.5f), P(25, 5, -4.5f) } },
            new Post { Name = "Scheepsdek", Points = new[] { P(121.6f, -30, 3.5f), P(121.6f, -48, 3.5f), P(136, -48, 3.5f), P(136, -32, 3.5f) }, Stays = true },
            new Post { Name = "Scheepsbrug", Points = new[] { P(128.8f, -62, 14.3f), P(125.5f, -66, 14.3f), P(128.8f, -60, 11.6f), P(128.8f, -60, 8.9f) }, Card = true, Stays = true }
        };

        private static Vector3 P(float x, float y, float z)
        {
            return new Vector3(x, y, z);
        }

        public static BlackwaterGuards Instance { get; private set; }
        public static readonly List<WorldDoor> Doors = new List<WorldDoor>();

        private GameObject prefab;
        private Transform building;
        private NavMeshDataInstance mesh;
        private bool alarmSeen;
        private float nextCheck;
        private int badPoints;

        public static void ServerStart(GameObject guardPrefab, NavMeshData data)
        {
            BlackwaterSite site = BlackwaterSite.Instance;
            if (guardPrefab == null || data == null || site == null || Instance != null)
            {
                return;
            }

            // Statisch: zonder dit neemt een nieuwe server de testinstelling van de vorige mee.
            GuardNpc.Blind = false;
            GuardNpc.ForceSleep = false;
            GuardNpc.ForgetAll();
            GameObject host = new GameObject("BlackwaterGuards");
            BlackwaterGuards guards = host.AddComponent<BlackwaterGuards>();
            guards.prefab = guardPrefab;
            guards.building = site.transform;
            guards.mesh = NavMesh.AddNavMeshData(data, site.transform.position, site.transform.rotation);
            guards.Prepare();
        }

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            mesh.Remove();
            Doors.Clear();
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Prepare()
        {
            Doors.Clear();
            foreach (WorldDoor door in WorldDoor.ServerAll())
            {
                if ((door.transform.position - building.position).sqrMagnitude < 150f * 150f)
                {
                    Doors.Add(door);
                }
            }

            badPoints = 0;
            foreach (Post post in Layout)
            {
                List<Vector3> route = new List<Vector3>();
                NavMeshPath path = new NavMeshPath();
                foreach (Vector3 point in post.Points)
                {
                    Vector3 world = building.TransformPoint(BlackwaterSite.Local(point.x, point.y, point.z));
                    if (NavMesh.SamplePosition(world + Vector3.up * 0.2f, out NavMeshHit hit, 3f, NavMesh.AllAreas)
                        && Physics.Raycast(hit.position + Vector3.up * 0.6f, Vector3.down, 1.2f, ServerBallistics.WorldMask, QueryTriggerInteraction.Ignore)
                        && (route.Count == 0 || (NavMesh.CalculatePath(route[0], hit.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete)))
                    {
                        route.Add(hit.position);
                    }
                    else
                    {
                        badPoints++;
                        Debug.LogWarning("[Sweep] Bewaker " + post.Name + ": punt " + point + " is niet bereikbaar.");
                    }
                }

                post.Route = route.ToArray();
                post.Guard = null;
                post.RespawnAt = 0f;
            }
        }

        private void Update()
        {
            BlackwaterSite site = BlackwaterSite.Instance;
            if (site == null || !site.IsServer || Time.time < nextCheck)
            {
                return;
            }

            nextCheck = Time.time + 0.5f;
            bool alarm = site.Alarm;
            if (alarm && !alarmSeen)
            {
                foreach (Post post in Layout)
                {
                    if (post.Guard != null && !post.Stays)
                    {
                        // Naar de generatorruimte, allemaal een andere plek bij de deur of in de gang.
                        Vector3 spot = BlackwaterSite.Local(39.5f + Random.Range(-4f, 4f), Random.value < 0.5f ? -20f : -25.5f, BlackwaterSite.Floors[0]);
                        post.Guard.ServerAlarm(building.TransformPoint(spot));
                    }
                }
            }

            alarmSeen = alarm;
            foreach (Post post in Layout)
            {
                if (post.Guard != null && post.Guard.IsSpawned)
                {
                    continue;
                }

                if (!ReferenceEquals(post.Guard, null))
                {
                    post.Guard = null;
                    post.RespawnAt = Time.time + RespawnTime;
                    continue;
                }

                if (Time.time >= post.RespawnAt && post.Route.Length > 0 && (post.RespawnAt <= 0f || Clear(post.Route[0])))
                {
                    Spawn(post);
                }
            }
        }

        private static bool Clear(Vector3 position)
        {
            foreach (PlayerHealth player in PlayerHealth.All)
            {
                if ((player.transform.position - position).sqrMagnitude < RespawnClear * RespawnClear)
                {
                    return false;
                }
            }

            return true;
        }

        private void Spawn(Post post)
        {
            GameObject instance = Instantiate(prefab, post.Route[0], Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            GuardNpc guard = instance.GetComponent<GuardNpc>();
            guard.ServerSetup(post.Name, post.Route, post.Card);
            instance.GetComponent<NetworkObject>().Spawn(true);
            post.Guard = guard;
        }

        // ------------------------------------------------------------------ testhulp

        /// <summary>Admin: 'bw wacht', 'bw wacht blind', 'bw wacht nieuw', 'bw wacht naar|voor 0-9' of 'bw wacht test'.</summary>
        public string ServerCommand(PlayerController self, string[] args, System.Action<string> reply)
        {
            string action = args.Length > 1 ? args[1].ToLowerInvariant() : "";
            if (action == "blind")
            {
                GuardNpc.Blind = !GuardNpc.Blind;
                return "Bewakers zien je " + (GuardNpc.Blind ? "niet meer." : "weer.");
            }

            if (action == "nieuw")
            {
                foreach (Post post in Layout)
                {
                    post.RespawnAt = 0f;
                }

                return "Dode bewakers komen terug.";
            }

            if ((action == "naar" || action == "voor") && args.Length > 2 && int.TryParse(args[2], out int index) && index >= 0 && index < Layout.Length && Layout[index].Guard != null)
            {
                Transform guard = Layout[index].Guard.transform;
                float side = action == "voor" ? 2.4f : -3f;
                Vector3 spot = guard.position + guard.forward * side;
                if (NavMesh.Raycast(guard.position, spot, out NavMeshHit edge, NavMesh.AllAreas))
                {
                    spot = Vector3.Lerp(guard.position, edge.position, 0.9f);
                }

                self.ServerTeleport(spot + Vector3.up * 0.1f);
                if (self.IsOwner)
                {
                    self.Look.SetLook(4f, guard.eulerAngles.y + (side > 0f ? 180f : 0f));
                }

                return (side > 0f ? "Voor " : "Achter ") + Layout[index].Name + ".";
            }

            if (action == "test")
            {
                StartCoroutine(Test(self, reply));
                return "Bewakerstest loopt...";
            }

            StringBuilder text = new StringBuilder("Bewakers (" + badPoints + " slechte routepunten" + (GuardNpc.Blind ? ", BLIND" : "") + "):");
            foreach (Post post in Layout)
            {
                text.Append("\n  ").Append(post.Guard != null ? post.Guard.Describe() : post.Name + ": weg, terug over " + Mathf.Max(0, Mathf.RoundToInt(post.RespawnAt - Time.time)) + " s");
            }

            return text.ToString();
        }

        private static bool InFrontOf(GuardNpc guard, float far, float near, out Vector3 place)
        {
            for (float distance = far; distance > near; distance -= 0.5f)
            {
                Vector3 candidate = guard.transform.position + guard.transform.forward * distance;
                if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 0.6f, NavMesh.AllAreas)
                    && !Physics.Linecast(guard.EyePosition, hit.position + Vector3.up * 1.5f, ServerBallistics.WorldMask, QueryTriggerInteraction.Ignore))
                {
                    place = hit.position;
                    return true;
                }
            }

            place = guard.transform.position;
            return false;
        }

        private IEnumerator Test(PlayerController self, System.Action<string> reply)
        {
            StringBuilder report = new StringBuilder();
            PlayerHealth health = self.GetComponent<PlayerHealth>();
            int good = 0;
            int bad = 0;
            void Check(string what, bool ok)
            {
                good += ok ? 1 : 0;
                bad += ok ? 0 : 1;
                report.Append(ok ? "\n  OK    " : "\n  FOUT  ").Append(what);
            }

            foreach (Post post in Layout)
            {
                post.RespawnAt = 0f;
            }

            GuardNpc.Blind = true;
            self.ServerTeleport(building.TransformPoint(BlackwaterSite.Local(4f, -31f, BlackwaterSite.Floors[0])) + Vector3.up * 0.2f);
            yield return new WaitForSeconds(1.5f);
            Check("routepunten bereikbaar (" + badPoints + " fout)", badPoints == 0);
            int alive = 0;
            foreach (Post post in Layout)
            {
                alive += post.Guard != null ? 1 : 0;
            }

            Check(alive + " van " + Layout.Length + " bewakers staan er", alive == Layout.Length);

            // Zo tref je ze in het echt aan: ze sliepen tot er iemand in de buurt kwam. Midden op hun route in slaap en weer wakker.
            yield return new WaitForSeconds(9f);
            GuardNpc.ForceSleep = true;
            yield return new WaitForSeconds(2.5f);
            GuardNpc.ForceSleep = false;

            // Lopen ze echt hun route, ook door deuren?
            Dictionary<Post, Vector3> before = new Dictionary<Post, Vector3>();
            Dictionary<Post, float> walked = new Dictionary<Post, float>();
            foreach (Post post in Layout)
            {
                if (post.Guard != null)
                {
                    before[post] = post.Guard.transform.position;
                    walked[post] = 0f;
                }
            }

            int doorsOpened = 0;
            HashSet<WorldDoor> open = new HashSet<WorldDoor>();
            float end = Time.time + 60f;
            while (Time.time < end)
            {
                foreach (WorldDoor door in Doors)
                {
                    if (door != null && door.IsOpen && open.Add(door))
                    {
                        doorsOpened++;
                    }
                }

                foreach (Post post in Layout)
                {
                    if (post.Guard != null && before.ContainsKey(post))
                    {
                        walked[post] += Vector3.Distance(before[post], post.Guard.transform.position);
                        before[post] = post.Guard.transform.position;
                    }
                }

                yield return new WaitForSeconds(0.25f);
            }

            foreach (KeyValuePair<Post, float> pair in walked)
            {
                Check(pair.Key.Name + " liep " + pair.Value.ToString("0") + " m in een minuut", pair.Value > 10f);
            }

            Check("deuren geopend onderweg: " + doorsOpened, doorsOpened > 0);

            // Alarm: komen ze naar de generator?
            foreach (Post post in Layout)
            {
                if (post.Guard != null && !post.Stays)
                {
                    post.Guard.ServerAlarm(building.TransformPoint(BlackwaterSite.Local(40f, -22f, BlackwaterSite.Floors[0])));
                }
            }

            yield return new WaitForSeconds(45f);
            int near = 0;
            Vector3 room = building.TransformPoint(BlackwaterSite.Local(40f, -22f, BlackwaterSite.Floors[0]));
            foreach (Post post in Layout)
            {
                near += post.Guard != null && (post.Guard.transform.position - room).magnitude < 20f ? 1 : 0;
            }

            Check("na 45 s alarm zijn er " + near + " bewakers bij de generator", near >= 3);

            // Zien en schieten: ga voor een bewaker staan.
            GuardNpc shooter = null;
            foreach (Post post in Layout)
            {
                if (post.Guard != null && post.Name == "Controlekamer")
                {
                    shooter = post.Guard;
                }
            }

            if (shooter != null)
            {
                health.ServerHeal();
                PlayerInventory inventory = self.GetComponent<PlayerInventory>();
                int torso = PlayerInventory.WearIndex(WearSlot.Bovenlijf);
                ItemStack wearing = inventory.GetSlot(torso);
                ItemDefinition uniform = ItemDatabase.Find("uniform");
                Check("uniform bestaat", uniform != null);
                if (uniform != null)
                {
                    // Vermomd: op 5 tot 9 meter voor zijn neus mag hij je niet herkennen.
                    inventory.SetSlot(torso, uniform.Create(1));
                    yield return new WaitForSeconds(0.3f);
                    Vector3 far = Vector3.zero;
                    bool space = false;
                    for (float until = Time.time + 40f; Time.time < until && !(space = InFrontOf(shooter, 9f, 5f, out far));)
                    {
                        yield return null; // hij kijkt tegen een muur: wachten tot er ruimte voor hem is
                    }

                    Check("vrije plek voor hem gevonden", space);
                    self.ServerTeleport(far + Vector3.up * 0.1f);
                    GuardNpc.ForgetAll();
                    GuardNpc.Blind = false;
                    bool recognised = false;
                    for (float until = Time.time + 3f; Time.time < until;)
                    {
                        recognised |= shooter.HasTarget;
                        yield return null;
                    }

                    Check("in uniform herkent hij je niet (" + Vector3.Distance(shooter.transform.position, self.transform.position).ToString("0") + " m)", !recognised);
                    GuardNpc.Blind = true;
                }

                inventory.SetSlot(torso, ItemStack.Empty);
                yield return new WaitForSeconds(0.3f);
                Vector3 front = Vector3.zero;
                for (float until = Time.time + 40f; Time.time < until && !InFrontOf(shooter, 9f, 2.5f, out front);)
                {
                    yield return null;
                }

                self.ServerTeleport(front + Vector3.up * 0.1f);
                GuardNpc.Blind = false;
                float started = Time.time;
                float seen = -1f;
                float hurt = -1f;
                while (Time.time - started < 15f && !health.IsDead)
                {
                    if (seen < 0f && shooter != null && shooter.HasTarget)
                    {
                        seen = Time.time - started;
                    }

                    if (hurt < 0f && health.Current < PlayerHealth.MaxHealth - 8f)
                    {
                        hurt = Time.time - started;
                    }

                    if (hurt >= 0f && health.Current < 45f)
                    {
                        break;
                    }

                    yield return null;
                }

                Check("op " + Vector3.Distance(front, shooter.transform.position).ToString("0") + " m: ziet je na " + seen.ToString("0.0") + " s", seen >= 0f);
                Check("raakt je na " + hurt.ToString("0.0") + " s, je hebt nog " + Mathf.CeilToInt(health.Current) + " hp na " + (Time.time - started).ToString("0.0") + " s", hurt >= 0f);

                inventory.SetSlot(torso, wearing);
                // Doodgaan: lichaam met loot.
                Vector3 place = shooter.transform.position;
                bool killed = shooter.ServerDamage(500f, null);
                yield return new WaitForSeconds(0.6f);
                bool body = false;
                foreach (Corpse corpse in FindObjectsByType<Corpse>(FindObjectsInactive.Exclude))
                {
                    body |= (corpse.transform.position - place).magnitude < 2.5f;
                }

                Check("bewaker sterft en laat een lichaam met loot achter", killed && body);
            }

            GuardNpc.Blind = false;
            health.ServerHeal();
            reply("Bewakerstest klaar: " + good + "/" + (good + bad) + " OK" + report);
        }
    }
}
