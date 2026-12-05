using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Server-authoritative top-down shooter player (blue sphere).
/// - Client sends movement & aim input via ServerRpc (rate-limited & validated).
/// - Server moves the player, spawns yellow forward-facing capsule bullets, and validates fire rate.
/// - Includes cheat test keys (G = score edit, T = teleport, X = rapid-fire spam) for authority demos.
/// </summary>
public class PlayerShooterController : NetworkBehaviour
{
    public static readonly List<PlayerShooterController> All = new List<PlayerShooterController>();
    public static PlayerShooterController Local { get; private set; }
    public static int TotalRejectedCheats { get; private set; }

    [SerializeField] private NetworkObject bulletPrefab;
    [SerializeField] private float moveSpeed = 8.5f;
    [SerializeField] private Color player1Color = new Color(0.15f, 0.45f, 1f);
    [SerializeField] private Color player2Color = new Color(0.25f, 0.72f, 1f);

    public readonly SyncVar<int> PlayerSlot = new SyncVar<int>(2);
    public readonly SyncVar<bool> IsAlive = new SyncVar<bool>(true);

    // Server-only movement & validation state
    private Vector3 _serverMove;
    private Vector3 _serverAim = Vector3.forward;
    private const double MinInputGap = 0.012;
    private double _lastInputTime = -1;
    private const double MinShootGap = 0.25;
    private double _lastShootTime = -1;
    private Vector2 _lastClientPos;
    private double _lastClientPosTime = -1;
    private bool _hasClientPos;
    private double _lastServerMoveTime = -1;
    private double _ignorePosCheckUntil;

    public static void ResetRejectedCheats() => TotalRejectedCheats = 0;

    private void ServerRecordRejectedCheat(string reason)
    {
        TotalRejectedCheats++;
        if (ArenaGameState.Instance != null && ArenaGameState.Instance.IsServerInitialized)
            ArenaGameState.Instance.RejectedCheats.Value = TotalRejectedCheats;
        Debug.Log($"[Server] Rejected cheat from client {OwnerId}: {reason}");
    }

    // Owner-local aim & auto-fire timer
    private Vector3 _localAimDir = Vector3.forward;
    private float _localFireCooldown;

    private Renderer _renderer;

    private void Awake()
    {
        _renderer = GetComponent<Renderer>();
        PlayerSlot.OnChange += (prev, next, asServer) => ApplyVisual();
        IsAlive.OnChange += (prev, next, asServer) => ApplyVisual();
    }

    public override void OnStartNetwork()
    {
        TimeManager.OnTick += OnTick;
    }

    public override void OnStopNetwork()
    {
        TimeManager.OnTick -= OnTick;
    }

    public override void OnStartServer()
    {
        if (!All.Contains(this)) All.Add(this);

        bool p1Taken = false, p2Taken = false;
        foreach (PlayerShooterController p in All)
        {
            if (p == this) continue;
            if (p.PlayerSlot.Value == 0) p1Taken = true;
            if (p.PlayerSlot.Value == 1) p2Taken = true;
        }

        PlayerSlot.Value = !p1Taken ? 0 : (!p2Taken ? 1 : 2);
        ServerResetForNewRound();

        string label = PlayerSlot.Value == 0 ? "Player 1" : (PlayerSlot.Value == 1 ? "Player 2" : "Spectator");
        Debug.Log($"[Server] Spawned {label} (client {OwnerId}, object #{ObjectId}).");
        ArenaGameState.Announce($"{label} joined");
    }

    public override void OnStopServer()
    {
        All.Remove(this);
        string label = PlayerSlot.Value == 0 ? "Player 1" : (PlayerSlot.Value == 1 ? "Player 2" : "Spectator");
        ArenaGameState.Announce($"{label} left");
    }

    public override void OnStartClient()
    {
        if (!All.Contains(this)) All.Add(this);
        if (IsOwner)
        {
            Local = this;
            Debug.Log($"[Client] I am client {OwnerId}, slot {PlayerSlot.Value}.");
        }
        gameObject.name = IsOwner ? $"Player {PlayerSlot.Value + 1} (Me)" : $"Player {PlayerSlot.Value + 1}";
        ApplyVisual();
    }

    public override void OnStopClient()
    {
        All.Remove(this);
        if (Local == this) Local = null;
    }

    public void ServerResetForNewRound()
    {
        if (!IsServerInitialized) return;

        IsAlive.Value = PlayerSlot.Value < 2;
        _serverMove = Vector3.zero;
        _serverAim = PlayerSlot.Value == 0 ? Vector3.right : Vector3.left;
        _hasClientPos = false;
        _ignorePosCheckUntil = Time.unscaledTimeAsDouble + 1.0;

        float x = PlayerSlot.Value == 0 ? -6f : (PlayerSlot.Value == 1 ? 6f : 0f);
        float y = PlayerSlot.Value < 2 ? ArenaConfig.EntityY : -10f;
        transform.position = new Vector3(x, y, 0f);
        transform.rotation = Quaternion.LookRotation(_serverAim, Vector3.up);
        ApplyVisual();
    }

    private void OnTick()
    {
        // 1. Owner reads keyboard/mouse and sends input intent to server
        if (IsOwner && IsAlive.Value && PlayerSlot.Value < 2)
        {
            Keyboard kb = Keyboard.current;
            float moveX = 0f, moveZ = 0f;
            if (kb != null)
            {
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) moveX += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed)  moveX -= 1f;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed)    moveZ += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed)  moveZ -= 1f;
            }
            UpdateLocalAim(moveX, moveZ);
            ServerSetInput(moveX, moveZ, _localAimDir.x, _localAimDir.z, transform.position.x, transform.position.z);
        }

        // 2. Server applies authoritative movement
        if (IsServerInitialized && IsAlive.Value && PlayerSlot.Value < 2)
        {
            if (ArenaGameState.Instance != null && ArenaGameState.Instance.MatchOver.Value)
            {
                _serverMove = Vector3.zero;
                return;
            }

            if (_serverMove.sqrMagnitude > 0.001f)
                _lastServerMoveTime = Time.unscaledTimeAsDouble;

            transform.position += _serverMove * moveSpeed * (float)TimeManager.TickDelta;
            ArenaConfig.ClampToArena(transform, 0.6f);

            if (_serverAim.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.LookRotation(_serverAim, Vector3.up);
        }
    }

    private void UpdateLocalAim(float moveX, float moveZ)
    {
        Mouse mouse = Mouse.current;
        Camera cam = Camera.main;
        if (mouse != null && cam != null)
        {
            Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());
            Plane ground = new Plane(Vector3.up, new Vector3(0f, ArenaConfig.EntityY, 0f));
            if (ground.Raycast(ray, out float enter))
            {
                Vector3 hitPoint = ray.GetPoint(enter);
                Vector3 dir = hitPoint - transform.position;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.01f)
                {
                    _localAimDir = dir.normalized;
                    return;
                }
            }
        }

        Vector3 moveDir = new Vector3(moveX, 0f, moveZ);
        if (moveDir.sqrMagnitude > 0.01f)
            _localAimDir = moveDir.normalized;
    }

    private void Update()
    {
        if (!IsOwner) return;

        Keyboard kb = Keyboard.current;
        Mouse mouse = Mouse.current;
        if (kb == null) return;

        // Restart match (R)
        if (kb.rKey.wasPressedThisFrame && ArenaGameState.Instance != null && ArenaGameState.Instance.MatchOver.Value)
        {
            ServerRequestRestart();
            return;
        }

        if (!IsAlive.Value || PlayerSlot.Value >= 2) return;

        UpdateLocalAim(0f, 0f);
        if (_localFireCooldown > 0f) _localFireCooldown -= Time.deltaTime;

        bool shootTap = kb.spaceKey.wasPressedThisFrame || (mouse != null && mouse.leftButton.wasPressedThisFrame);
        bool shootHold = (mouse != null && mouse.leftButton.isPressed) && _localFireCooldown <= 0f;

        if (shootTap || shootHold)
        {
            _localFireCooldown = 0.28f;
            ServerRequestShoot(_localAimDir);
        }

        // ---- CHEAT TEST KEYS (For Part A & Part B Authority Demos) ----

        // Key G: Direct SyncVar score write (Fails on Dedicated / Listen Guest; Succeeds on Listen Host!)
        if (kb.gKey.wasPressedThisFrame && ArenaGameState.Instance != null)
        {
            Debug.Log("[Cheat] Attempting direct score edit (G): Player1Score = 99");
            ArenaGameState.Instance.Player1Score.Value = 99;
            if (!IsServerInitialized)
                ServerRejectCheat("SCORE CHEAT REJECTED — ServerOnly SyncVar!");
        }

        // Key T: Direct local teleport (Snaps back on Dedicated / Listen Guest; Stays on Listen Host!)
        if (kb.tKey.wasPressedThisFrame)
        {
            Debug.Log("[Cheat] Attempting direct teleport (T) to center");
            transform.position = new Vector3(0f, ArenaConfig.EntityY, 0f);
        }

        // Key X: Rapid-fire spam cheat (10 ServerRpcs in 1 frame -> server accepts 1, refuses 9)
        if (kb.xKey.wasPressedThisFrame)
        {
            Debug.Log("[Cheat] Attempting 10x rapid-fire spam (X)");
            for (int i = 0; i < 10; i++)
                ServerRequestShoot(_localAimDir);
        }

        // Key I: Direct SyncVar invincibility toggle (Fails on Dedicated / Listen Guest; Succeeds on Listen Host!)
        if (kb.iKey.wasPressedThisFrame && ArenaGameState.Instance != null)
        {
            Debug.Log("[Cheat] Attempting direct invincibility toggle (I)");
            ArenaGameState.Instance.Invincible.Value = !ArenaGameState.Instance.Invincible.Value;
            if (!IsServerInitialized)
                ServerRejectCheat("INVINCIBLE CHEAT REJECTED — ServerOnly SyncVar!");
        }
    }

    [ServerRpc]
    private void ServerSetInput(float moveX, float moveZ, float aimX, float aimZ, float clientX, float clientZ)
    {
        if (float.IsNaN(moveX) || float.IsNaN(moveZ) || float.IsNaN(aimX) || float.IsNaN(aimZ) ||
            float.IsNaN(clientX) || float.IsNaN(clientZ)) return;
        if (PlayerSlot.Value >= 2 || !IsAlive.Value) return;

        double now = Time.unscaledTimeAsDouble;
        if (_lastInputTime >= 0 && now - _lastInputTime < MinInputGap)
            return;
        _lastInputTime = now;

        if (!Owner.IsLocalClient && now >= _ignorePosCheckUntil)
        {
            Vector2 clientPos = new Vector2(clientX, clientZ);
            Vector2 serverPos = new Vector2(transform.position.x, transform.position.z);
            float drift = Vector2.Distance(clientPos, serverPos);

            double elapsed = _lastClientPosTime >= 0 ? now - _lastClientPosTime : 0.05;
            float maxStep = moveSpeed * Mathf.Clamp((float)elapsed, 0.05f, 0.5f) + 0.85f;
            bool jumped = _hasClientPos && Vector2.Distance(clientPos, _lastClientPos) > maxStep;
            bool idleDrift = _serverMove.sqrMagnitude < 0.001f && _lastServerMoveTime >= 0 && (now - _lastServerMoveTime) > 0.45 && drift > 0.35f;
            bool initialIdleDrift = _serverMove.sqrMagnitude < 0.001f && _lastServerMoveTime < 0 && drift > 0.35f;
            bool hugeDrift = drift > 3.5f;

            if (jumped || idleDrift || initialIdleDrift || hugeDrift)
            {
                ServerRecordRejectedCheat("Teleport rejected — Server Authority!");
                _ignorePosCheckUntil = now + 0.6;
                _hasClientPos = false;
                TargetTeleportRefused(Owner, transform.position, "TELEPORT REJECTED — Server Authority!");
            }
            else
            {
                _lastClientPos = clientPos;
                _lastClientPosTime = now;
                _hasClientPos = true;
            }
        }

        Vector3 move = new Vector3(moveX, 0f, moveZ);
        if (move.sqrMagnitude > 1f) move.Normalize();
        _serverMove = move;

        Vector3 aim = new Vector3(aimX, 0f, aimZ);
        if (aim.sqrMagnitude > 0.001f) _serverAim = aim.normalized;
    }

    [ServerRpc]
    private void ServerRequestShoot(Vector3 aimDir)
    {
        if (ArenaGameState.Instance == null || bulletPrefab == null) return;

        double now = Time.unscaledTimeAsDouble;
        if (_lastShootTime >= 0 && now - _lastShootTime < MinShootGap)
        {
            ServerRecordRejectedCheat("TOO FAST — Shoot Rate Limited!");
            TargetRefused(Owner, "TOO FAST — Shoot Rate Limited!");
            return;
        }
        _lastShootTime = now;

        if (ArenaGameState.Instance.MatchOver.Value || !IsAlive.Value || PlayerSlot.Value >= 2)
            return;

        if (float.IsNaN(aimDir.x) || float.IsNaN(aimDir.z)) return;
        aimDir.y = 0f;
        Vector3 dir = aimDir.sqrMagnitude > 0.001f ? aimDir.normalized : _serverAim;
        if (dir.sqrMagnitude < 0.001f) dir = Vector3.forward;

        Vector3 spawnPos = transform.position + dir * 1.05f;
        spawnPos.y = ArenaConfig.EntityY;

        NetworkObject bulletNob = Instantiate(bulletPrefab, spawnPos, Quaternion.LookRotation(dir, Vector3.up));
        NetworkBullet bullet = bulletNob.GetComponent<NetworkBullet>();
        if (bullet != null) bullet.ServerInit(PlayerSlot.Value, dir);
        ServerManager.Spawn(bulletNob);
    }

    [ServerRpc]
    private void ServerRejectCheat(string reason)
    {
        if (Owner.IsLocalClient) return;
        ServerRecordRejectedCheat(reason);
        TargetRefused(Owner, reason);
    }

    [ServerRpc(RequireOwnership = false)]
    private void ServerRequestRestart()
    {
        ArenaGameState.Instance?.ServerRestartMatch();
    }

    [TargetRpc]
    private void TargetRefused(NetworkConnection target, string reason)
    {
        ShooterHud.Flash(reason);
    }

    [TargetRpc]
    private void TargetTeleportRefused(NetworkConnection target, Vector3 serverPos, string reason)
    {
        transform.position = serverPos;
        ShooterHud.Flash(reason);
    }

    private void ApplyVisual()
    {
        if (_renderer == null) _renderer = GetComponent<Renderer>();
        if (_renderer == null) return;

        bool visible = PlayerSlot.Value < 2 && IsAlive.Value;
        _renderer.enabled = visible;
        if (visible)
            _renderer.material.color = PlayerSlot.Value == 0 ? player1Color : player2Color;
    }
}
