using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Steamworks;
using Sweep.Core;
using Sweep.SceneManagement;
using Sweep.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Sweep.Networking
{
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public sealed class SteamService : MonoBehaviour
    {
        public const string JoinArgument = "+sweep_join";

        private static SteamService instance;
        private static bool initialized;
        private static readonly Dictionary<ulong, Texture2D> avatars = new Dictionary<ulong, Texture2D>();

        private Callback<GetAuthSessionTicketResponse_t> ticketCallback;
        private Callback<ValidateAuthTicketResponse_t> validateCallback;
        private Callback<PersonaStateChange_t> personaCallback;
        private Callback<GameRichPresenceJoinRequested_t> joinCallback;

        private HAuthTicket currentTicket = HAuthTicket.Invalid;
        private TaskCompletionSource<bool> ticketWait;
        private string pendingJoinCode;

        public static bool IsReady => initialized;

        public static event Action<ulong, ulong, bool> AuthValidated;
        public static event Action<ulong> PersonaChanged;

        public static ulong LocalSteamId => initialized ? SteamUser.GetSteamID().m_SteamID : 0UL;

        public static string LocalName => initialized ? SteamFriends.GetPersonaName() : Environment.UserName;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            if (instance != null)
            {
                return;
            }

            GameObject host = new GameObject("SteamService");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<SteamService>();
        }

        private void Awake()
        {
            if (!initialized)
            {
                try
                {
                    initialized = SteamAPI.Init();
                }
                catch (Exception exception)
                {
                    initialized = false;
                    Debug.LogWarning("[Sweep] Steam kon niet starten: " + exception.Message);
                }
            }

            if (!initialized)
            {
                Debug.LogWarning("[Sweep] Steam is niet actief. Start Steam om met je Steam-account te spelen.");
                return;
            }

            ticketCallback = Callback<GetAuthSessionTicketResponse_t>.Create(OnTicket);
            validateCallback = Callback<ValidateAuthTicketResponse_t>.Create(OnValidateTicket);
            personaCallback = Callback<PersonaStateChange_t>.Create(OnPersona);
            joinCallback = Callback<GameRichPresenceJoinRequested_t>.Create(OnJoinRequested);

            Debug.Log("[Sweep] Steam ingelogd als " + LocalName + " (" + LocalSteamId + ").");
            pendingJoinCode = ReadJoinCode(Environment.GetCommandLineArgs());
        }

        private void Start()
        {
            RegisterCommands();
        }

        private void Update()
        {
            if (initialized)
            {
                SteamAPI.RunCallbacks();
            }

            TryPendingJoin();
        }

        private void OnApplicationQuit()
        {
            if (!initialized)
            {
                return;
            }

            CancelTicket();
            SteamFriends.ClearRichPresence();
            SteamAPI.Shutdown();
            initialized = false;
        }

        private void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
            }
        }

        public static async Task<byte[]> CreateTicketAsync()
        {
            if (!initialized || instance == null)
            {
                return null;
            }

            instance.CancelTicketInternal();
            byte[] buffer = new byte[1024];
            SteamNetworkingIdentity identity = new SteamNetworkingIdentity();
            instance.ticketWait = new TaskCompletionSource<bool>();
            instance.currentTicket = SteamUser.GetAuthSessionTicket(buffer, buffer.Length, out uint length, ref identity);
            if (instance.currentTicket == HAuthTicket.Invalid || length == 0)
            {
                return null;
            }

            Task finished = await Task.WhenAny(instance.ticketWait.Task, Task.Delay(5000));
            if (finished != instance.ticketWait.Task || !instance.ticketWait.Task.Result)
            {
                Debug.LogWarning("[Sweep] Steam-ticket niet bevestigd, toch proberen.");
            }

            byte[] ticket = new byte[length];
            Array.Copy(buffer, ticket, length);
            return ticket;
        }

        public static void CancelTicket()
        {
            if (instance != null)
            {
                instance.CancelTicketInternal();
            }
        }

        public static bool BeginAuth(byte[] ticket, ulong steamId)
        {
            if (!initialized || ticket == null)
            {
                return false;
            }

            EBeginAuthSessionResult result = SteamUser.BeginAuthSession(ticket, ticket.Length, new CSteamID(steamId));
            if (result != EBeginAuthSessionResult.k_EBeginAuthSessionResultOK)
            {
                Debug.LogWarning("[Sweep] Steam-ticket geweigerd voor " + steamId + ": " + result);
                return false;
            }

            return true;
        }

        public static void EndAuth(ulong steamId)
        {
            if (initialized && steamId != 0)
            {
                SteamUser.EndAuthSession(new CSteamID(steamId));
            }
        }

        public static string GetName(ulong steamId)
        {
            if (!initialized || steamId == 0)
            {
                return null;
            }

            CSteamID id = new CSteamID(steamId);
            if (steamId == LocalSteamId)
            {
                return SteamFriends.GetPersonaName();
            }

            if (SteamFriends.RequestUserInformation(id, true))
            {
                return null;
            }

            string name = SteamFriends.GetFriendPersonaName(id);
            return string.IsNullOrEmpty(name) || name == "[unknown]" ? null : name;
        }

        public static Texture2D GetAvatar(ulong steamId)
        {
            if (!initialized || steamId == 0)
            {
                return null;
            }

            if (avatars.TryGetValue(steamId, out Texture2D cached))
            {
                return cached;
            }

            CSteamID id = new CSteamID(steamId);
            int image = SteamFriends.GetMediumFriendAvatar(id);
            if (image == 0)
            {
                SteamFriends.RequestUserInformation(id, false);
                return null;
            }

            if (image == -1 || !SteamUtils.GetImageSize(image, out uint width, out uint height) || width == 0)
            {
                return null;
            }

            int size = (int)(width * height * 4);
            byte[] data = new byte[size];
            if (!SteamUtils.GetImageRGBA(image, data, size))
            {
                return null;
            }

            byte[] flipped = new byte[size];
            int row = (int)width * 4;
            for (int y = 0; y < height; y++)
            {
                Array.Copy(data, y * row, flipped, ((int)height - 1 - y) * row, row);
            }

            Texture2D texture = new Texture2D((int)width, (int)height, TextureFormat.RGBA32, false);
            texture.LoadRawTextureData(flipped);
            texture.Apply();
            avatars[steamId] = texture;
            return texture;
        }

        public static void SetJoinCode(string code, string status)
        {
            if (!initialized)
            {
                return;
            }

            if (string.IsNullOrEmpty(code))
            {
                SteamFriends.SetRichPresence("connect", "");
            }
            else
            {
                SteamFriends.SetRichPresence("connect", JoinArgument + " " + code);
            }

            SteamFriends.SetRichPresence("status", status);
        }

        public static void ClearPresence()
        {
            if (initialized)
            {
                SteamFriends.ClearRichPresence();
            }
        }

        public static bool OpenInviteDialog(string code)
        {
            if (!initialized || string.IsNullOrEmpty(code))
            {
                return false;
            }

            SteamFriends.ActivateGameOverlayInviteDialogConnectString(JoinArgument + " " + code);
            return true;
        }

        private void CancelTicketInternal()
        {
            if (initialized && currentTicket != HAuthTicket.Invalid)
            {
                SteamUser.CancelAuthTicket(currentTicket);
            }

            currentTicket = HAuthTicket.Invalid;
        }

        private void OnTicket(GetAuthSessionTicketResponse_t result)
        {
            if (result.m_hAuthTicket == currentTicket && ticketWait != null)
            {
                ticketWait.TrySetResult(result.m_eResult == EResult.k_EResultOK);
            }
        }

        private void OnValidateTicket(ValidateAuthTicketResponse_t result)
        {
            bool ok = result.m_eAuthSessionResponse == EAuthSessionResponse.k_EAuthSessionResponseOK;
            if (!ok)
            {
                Debug.LogWarning("[Sweep] Steam-sessie van " + result.m_SteamID.m_SteamID + ": " + result.m_eAuthSessionResponse);
            }

            AuthValidated?.Invoke(result.m_SteamID.m_SteamID, result.m_OwnerSteamID.m_SteamID, ok);
        }

        private void OnPersona(PersonaStateChange_t change)
        {
            avatars.Remove(change.m_ulSteamID);
            PersonaChanged?.Invoke(change.m_ulSteamID);
        }

        private void OnJoinRequested(GameRichPresenceJoinRequested_t request)
        {
            string code = ReadJoinCode(request.m_rgchConnect.Split(' '));
            if (string.IsNullOrEmpty(code))
            {
                return;
            }

            Debug.Log("[Sweep] Steam-uitnodiging ontvangen voor servercode " + code + ".");
            pendingJoinCode = code;
        }

        private void TryPendingJoin()
        {
            if (string.IsNullOrEmpty(pendingJoinCode) || GameRoot.Instance == null || GameRoot.Instance.Scenes.IsBusy)
            {
                return;
            }

            if (SceneManager.GetActiveScene().name != SceneNames.MainMenu)
            {
                if (Unity.Netcode.NetworkManager.Singleton != null && Unity.Netcode.NetworkManager.Singleton.IsListening)
                {
                    Debug.LogWarning("[Sweep] Je zit al in een server. Verlaat hem eerst en klik dan opnieuw op deelnemen.");
                    pendingJoinCode = null;
                }

                return;
            }

            NetworkSession.JoinCode = pendingJoinCode;
            pendingJoinCode = null;
            DevConsole.Connect(PlaceholderServerListProvider.JoinId, "Servercode " + NetworkSession.JoinCode);
        }

        private static string ReadJoinCode(string[] args)
        {
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == JoinArgument)
                {
                    return args[i + 1].Trim().ToUpperInvariant();
                }
            }

            return null;
        }

        private static void RegisterCommands()
        {
            DevConsole.Register("invite", "invite", "Opent de Steam-overlay om vrienden uit te nodigen voor jouw server.", args =>
            {
                string code = !string.IsNullOrEmpty(NetworkSession.HostCode) ? NetworkSession.HostCode : NetworkSession.JoinCode;
                if (string.IsNullOrEmpty(code) || Unity.Netcode.NetworkManager.Singleton == null || !Unity.Netcode.NetworkManager.Singleton.IsListening)
                {
                    DevConsole.Print("Je zit niet in een server met servercode.");
                    return;
                }

                OpenInviteDialog(code);
                DevConsole.Print("Steam-uitnodiging geopend. Werkt de overlay niet? Vrienden kunnen ook via je Steam-profiel op 'Deelnemen aan spel' klikken.");
            });

            DevConsole.Register("steam", "steam", "Laat je Steam-naam en SteamID zien.", args =>
            {
                DevConsole.Print(initialized ? LocalName + "  ·  SteamID " + LocalSteamId : "Steam is niet actief.");
            });
        }
    }
}
