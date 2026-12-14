using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

/// <summary>
/// Server-authoritative match state: both players' scores, match-over state, and event feed.
/// Automatically replicates to late-joining clients via FishNet SyncVars and SyncList.
/// </summary>
public class ArenaGameState : NetworkBehaviour
{
    public static ArenaGameState Instance { get; private set; }

    [SerializeField] private float matchDurationSeconds = 180f; // 3 minutes

    public readonly SyncVar<int> Player1Score = new SyncVar<int>(0);
    public readonly SyncVar<int> Player2Score = new SyncVar<int>(0);
    public readonly SyncVar<float> RemainingSeconds = new SyncVar<float>(180f);
    public readonly SyncVar<bool> MatchOver = new SyncVar<bool>(false);
    public readonly SyncVar<bool> Invincible = new SyncVar<bool>(false);
    public readonly SyncVar<int> RejectedCheats = new SyncVar<int>(0);
    public readonly SyncVar<string> StatusMessage = new SyncVar<string>("Shoot Red Spheres! Survive 3:00!");
    public readonly SyncList<string> Feed = new SyncList<string>();

    private void Awake()
    {
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public override void OnStartServer()
    {
        RemainingSeconds.Value = matchDurationSeconds;
        PlayerShooterController.ResetRejectedCheats();
        RejectedCheats.Value = 0;
    }

    private void Update()
    {
        if (!IsServerInitialized || MatchOver.Value) return;

        bool hasPlayer = false;
        foreach (PlayerShooterController p in PlayerShooterController.All)
        {
            if (p != null && p.IsAlive.Value && p.PlayerSlot.Value < 2)
            {
                hasPlayer = true;
                break;
            }
        }
        if (!hasPlayer) return;

        RemainingSeconds.Value = Mathf.Max(0f, RemainingSeconds.Value - Time.deltaTime);
        if (RemainingSeconds.Value <= 0f)
        {
            ServerTimeUp();
        }
    }

    private void ServerTimeUp()
    {
        if (!IsServerInitialized || MatchOver.Value) return;

        MatchOver.Value = true;
        int p1 = Player1Score.Value;
        int p2 = Player2Score.Value;
        string winner = p1 > p2 ? "Player 1 Wins!" : (p2 > p1 ? "Player 2 Wins!" : "Draw!");
        string msg = $"Time Up! {winner} ({p1} : {p2}) (Press R to Restart)";

        StatusMessage.Value = msg;
        Announce(msg);
        ObserversMatchEnded(msg);
    }

    public static void Announce(string line)
    {
        if (Instance == null || !Instance.IsServerInitialized) return;
        Instance.Feed.Add(line);
        while (Instance.Feed.Count > 5)
            Instance.Feed.RemoveAt(0);
    }

    /// <summary>
    /// Server-only: awards points to Player 1 (slot 0) or Player 2 (slot 1).
    /// </summary>
    public void ServerAddScore(int slot, int delta)
    {
        if (!IsServerInitialized || MatchOver.Value) return;

        if (slot == 0)
            Player1Score.Value += delta;
        else if (slot == 1)
            Player2Score.Value += delta;
    }

    /// <summary>
    /// Server-only: called when a red enemy touches any alive player. Immediately ends the match.
    /// </summary>
    public void ServerPlayerDied(PlayerShooterController victim)
    {
        if (!IsServerInitialized || MatchOver.Value || victim == null) return;

        victim.IsAlive.Value = false;
        MatchOver.Value = true;

        string victimName = victim.PlayerSlot.Value == 0 ? "Player 1" : "Player 2";
        string winnerName = victim.PlayerSlot.Value == 0 ? "Player 2" : "Player 1";

        string msg = $"{victimName} Died! {winnerName} Wins! (Press R to Restart)";
        StatusMessage.Value = msg;
        Announce(msg);
        ObserversMatchEnded(msg);
    }

    /// <summary>
    /// Server-only: resets scores, despawns enemies/bullets, and respawns players for a fresh round.
    /// </summary>
    public void ServerRestartMatch()
    {
        if (!IsServerInitialized) return;

        // Despawn all active enemies
        List<NetworkEnemy> enemies = new List<NetworkEnemy>(NetworkEnemy.All);
        foreach (NetworkEnemy e in enemies)
        {
            if (e != null && e.IsSpawned)
                ServerManager.Despawn(e.NetworkObject);
        }

        // Despawn all active bullets
        List<NetworkBullet> bullets = new List<NetworkBullet>(NetworkBullet.All);
        foreach (NetworkBullet b in bullets)
        {
            if (b != null && b.IsSpawned)
                ServerManager.Despawn(b.NetworkObject);
        }

        Player1Score.Value = 0;
        Player2Score.Value = 0;
        RemainingSeconds.Value = matchDurationSeconds;
        PlayerShooterController.ResetRejectedCheats();
        RejectedCheats.Value = 0;
        MatchOver.Value = false;
        StatusMessage.Value = "Match Restarted! Shoot Red Spheres!";
        Feed.Clear();
        Announce("New round started!");

        foreach (PlayerShooterController p in PlayerShooterController.All)
        {
            if (p != null && p.PlayerSlot.Value < 2)
                p.ServerResetForNewRound();
        }
    }

    [ObserversRpc]
    private void ObserversMatchEnded(string msg)
    {
        ShooterHud.Flash(msg);
    }
}
