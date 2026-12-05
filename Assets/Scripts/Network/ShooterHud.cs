using System;
using FishNet;
using FishNet.Managing;
using FishNet.Transporting;
using UnityEngine;

/// <summary>
/// Top-left HUD for both Dedicated Server and Listen Server architectures.
/// Shows both players' scores at top-left, RTT, 150 ms latency simulator toggle, and connection buttons.
/// </summary>
public class ShooterHud : MonoBehaviour
{
    [SerializeField] private bool allowHostMode = false; // false on 'dedicated' branch, true on 'listen' branch
    [SerializeField] private string serverAddress = "127.0.0.1";
    [SerializeField] private ushort port = 7770;

    private NetworkManager _nm;
    private LocalConnectionState _serverState = LocalConnectionState.Stopped;
    private LocalConnectionState _clientState = LocalConnectionState.Stopped;
    private bool _wasClientStarted;
    private bool _manualClientStop;
    private bool _simLatency150;

    private static string _flashMessage = "";
    private static float _flashTimer;

    public static void Flash(string msg)
    {
        _flashMessage = msg;
        _flashTimer = 3.5f;
    }

    private void Start()
    {
        _nm = InstanceFinder.NetworkManager;
        if (_nm == null) return;

        _nm.ServerManager.OnServerConnectionState += OnServerState;
        _nm.ClientManager.OnClientConnectionState += OnClientState;

        if (!Application.isBatchMode)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-connect")
                {
                    serverAddress = args[i + 1];
                    StartClient();
                    break;
                }
            }
        }
    }

    private void OnDestroy()
    {
        if (_nm == null) return;
        _nm.ServerManager.OnServerConnectionState -= OnServerState;
        _nm.ClientManager.OnClientConnectionState -= OnClientState;
    }

    private void Update()
    {
        if (_flashTimer > 0f)
        {
            _flashTimer -= Time.deltaTime;
            if (_flashTimer <= 0f) _flashMessage = "";
        }
    }

    private void OnServerState(ServerConnectionStateArgs args) => _serverState = args.ConnectionState;

    private void OnClientState(ClientConnectionStateArgs args)
    {
        _clientState = args.ConnectionState;
        if (args.ConnectionState == LocalConnectionState.Started)
        {
            _wasClientStarted = true;
            _manualClientStop = false;
        }
        else if (args.ConnectionState == LocalConnectionState.Stopped)
        {
            if (_wasClientStarted && !_manualClientStop && _serverState != LocalConnectionState.Started)
                Flash("HOST / SERVER DISCONNECTED");
            _wasClientStarted = false;
            _manualClientStop = false;
        }
    }

    private void StartClient()
    {
        string host = serverAddress.Trim();
        ushort p = port;
        int colon = host.LastIndexOf(':');
        if (colon > 0 && ushort.TryParse(host.Substring(colon + 1), out ushort parsed))
        {
            p = parsed;
            host = host.Substring(0, colon);
        }
        if (string.IsNullOrEmpty(host)) host = "127.0.0.1";
        _nm.ClientManager.StartConnection(host, p);
    }

    private void ApplyLatencySimulator(bool enable150Ms)
    {
        _simLatency150 = enable150Ms;
        if (_nm == null) return;
        var sim = _nm.TransportManager.LatencySimulator;
        sim.SetLatency(enable150Ms ? 150 : 0); // 150 ms simulated latency -> ~150 ms RTT when toggled on Server/Host
        sim.SetEnabled(enable150Ms);
    }

    private void OnGUI()
    {
        if (_nm == null) return;

        GUIStyle bold = new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold, richText = true };
        GUIStyle scoreStyle = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold, richText = true };

        GUILayout.BeginArea(new Rect(12, 12, 340, Screen.height - 24));
        GUILayout.BeginVertical(GUI.skin.box);

        // --- Top-Left Scoreboard & 3-Minute Timer (Always visible when connected) ---
        ArenaGameState gs = ArenaGameState.Instance;
        if (gs != null && (_serverState == LocalConnectionState.Started || _clientState == LocalConnectionState.Started))
        {
            int totalSecs = Mathf.CeilToInt(Mathf.Max(0f, gs.RemainingSeconds.Value));
            int mins = totalSecs / 60;
            int secs = totalSecs % 60;
            GUILayout.Label($"<color=#55aaff>P1: {gs.Player1Score.Value}</color>  |  <color=#77ccff>P2: {gs.Player2Score.Value}</color>  |  <b>Time: {mins:00}:{secs:00}</b>", scoreStyle);
            if (gs.MatchOver.Value)
                GUILayout.Label($"<b><color=#ff5555>GAME OVER: {gs.StatusMessage.Value}</color></b>", bold);
            else
                GUILayout.Label($"<b>{gs.StatusMessage.Value}</b>", bold);
            GUILayout.Space(6);
        }
        else
        {
            string modeTitle = allowHostMode ? "ARENA SHOOTER — Listen Server" : "ARENA SHOOTER — Dedicated Server";
            GUILayout.Label($"<b>{modeTitle}</b>", bold);
        }

        // --- Connection Controls ---
        if (allowHostMode)
        {
            if (_serverState == LocalConnectionState.Stopped && _clientState == LocalConnectionState.Stopped)
            {
                if (GUILayout.Button("Start Host", GUILayout.Height(30)))
                {
                    _nm.ServerManager.StartConnection();
                    _nm.ClientManager.StartConnection("127.0.0.1", port);
                }
                GUILayout.Space(4);

                GUILayout.BeginHorizontal();
                GUILayout.Label("IP:", GUILayout.Width(25));
                serverAddress = GUILayout.TextField(serverAddress);
                GUILayout.EndHorizontal();

                if (GUILayout.Button("Start Client", GUILayout.Height(30)))
                    StartClient();
            }
            else if (_serverState == LocalConnectionState.Started && _clientState == LocalConnectionState.Started)
            {
                if (GUILayout.Button("Stop Host", GUILayout.Height(28)))
                {
                    _manualClientStop = true;
                    _nm.ClientManager.StopConnection();
                    _nm.ServerManager.StopConnection(true);
                }
            }
            else
            {
                GUILayout.BeginHorizontal();
                if (_serverState == LocalConnectionState.Started && GUILayout.Button("Stop Server"))
                    _nm.ServerManager.StopConnection(true);
                if (_clientState == LocalConnectionState.Started && GUILayout.Button("Stop Client"))
                {
                    _manualClientStop = true;
                    _nm.ClientManager.StopConnection();
                }
                GUILayout.EndHorizontal();
            }
        }
        else
        {
            // Dedicated Server mode: Server and Client controls are independent
            if (_serverState == LocalConnectionState.Stopped)
            {
                if (GUILayout.Button("Start Server", GUILayout.Height(28)))
                    _nm.ServerManager.StartConnection();
            }
            else
            {
                if (GUILayout.Button($"Stop Server [{_serverState}]", GUILayout.Height(28)))
                    _nm.ServerManager.StopConnection(true);
            }

            GUILayout.Space(4);
            GUILayout.BeginHorizontal();
            GUILayout.Label("IP:", GUILayout.Width(25));
            serverAddress = GUILayout.TextField(serverAddress);
            GUILayout.EndHorizontal();

            if (_clientState == LocalConnectionState.Stopped)
            {
                if (GUILayout.Button("Start Client", GUILayout.Height(28)))
                    StartClient();
            }
            else
            {
                if (GUILayout.Button($"Stop Client [{_clientState}]", GUILayout.Height(28)))
                {
                    _manualClientStop = true;
                    _nm.ClientManager.StopConnection();
                }
            }
        }

        if (_serverState != LocalConnectionState.Stopped || _clientState != LocalConnectionState.Stopped)
        {
            GUILayout.Space(4);
            if (_clientState == LocalConnectionState.Started)
            {
                var local = PlayerShooterController.Local;
                string myName = local != null && local.PlayerSlot.Value < 2 ? $"Player {local.PlayerSlot.Value + 1}" : "Spectator";
                GUILayout.Label($"Role: {myName} (Id {_nm.ClientManager.Connection.ClientId})");
                GUILayout.Label($"RTT (Ping): {_nm.TimeManager.RoundTripTime} ms");
            }
            if (_serverState == LocalConnectionState.Started)
                GUILayout.Label($"Server Clients: {_nm.ServerManager.Clients.Count} | Enemies: {NetworkEnemy.All.Count}");
            if (_serverState == LocalConnectionState.Started || _clientState == LocalConnectionState.Started)
            {
                int rejectedCount = gs != null ? gs.RejectedCheats.Value : PlayerShooterController.TotalRejectedCheats;
                GUILayout.Label($"Rejected Cheats: {rejectedCount}");
            }
            GUILayout.Label($"Tick: {_nm.TimeManager.Tick}");

            // 150 ms Latency Simulator Toggle (Available on Server or Host/Client for easy testing)
            bool nextLat = GUILayout.Toggle(_simLatency150, "Simulate 150 ms Latency");
            if (nextLat != _simLatency150) ApplyLatencySimulator(nextLat);

            // Server/Host-only Invincibility Toggle for easy dual-screen recording
            if (_serverState == LocalConnectionState.Started && gs != null)
            {
                bool nextInv = GUILayout.Toggle(gs.Invincible.Value, "Invincible (Server/Host Recording)");
                if (nextInv != gs.Invincible.Value) gs.Invincible.Value = nextInv;
            }
            else if (gs != null && gs.Invincible.Value)
            {
                GUILayout.Label("<b><color=#55ff88>INVINCIBLE MODE ON</color></b>", bold);
            }
        }

        // --- Controls & Feed ---
        if (_clientState == LocalConnectionState.Started)
        {
            GUILayout.Space(4);
            GUILayout.Label("Move: WASD | Aim: Mouse | Shoot: LMB/Space | R: Restart");
            GUILayout.Label("Cheats: G (Score=99) | T (Teleport) | X (Spam) | I (Invincible)");
        }

        if (gs != null && gs.Feed.Count > 0)
        {
            GUILayout.Space(4);
            foreach (string line in gs.Feed)
                GUILayout.Label(line);
        }

        if (!string.IsNullOrEmpty(_flashMessage))
        {
            GUILayout.Space(6);
            GUI.color = Color.yellow;
            GUILayout.Box($"*** {_flashMessage} ***", GUILayout.Height(30));
            GUI.color = Color.white;
        }

        GUILayout.EndVertical();
        GUILayout.EndArea();
    }
}
