# DGD0005 Final Project — Top-Down Arena Shooter

**Engine & Networking Versions:**
- **Unity:** `6000.3.2f1`
- **FishNet:** `4.7.3R` (Tugboat UDP Transport, Port `7770`)

**Repository Branches:**
- `dedicated` — **Part A: Dedicated Server** (`allowHostMode = false`)
- `listen` — **Part B: Listen Server** (`allowHostMode = true`)
- `main` — Shared documentation & overview

---

## Game Rules & Controls

- **Arena:** Wide top-down ground plane (`Arena.unity`) enclosed by boundary walls.
- **Players:** Blue spheres controlled by Player 1 and Player 2.
- **Enemies:** Red spheres spawned periodically by the server at least 10 units away from alive players, chasing the nearest player.
- **Projectiles:** Yellow forward-facing capsules fired toward the cursor/aim direction. Hitting a red sphere destroys both the bullet and the enemy and awards **+1 score** to that player.
- **End Condition:** Top-left HUD displays both players' scores (`P1 | P2`), a **3-minute countdown (`03:00`)**, and RTT. As soon as **one player is touched by a red enemy sphere**, the match ends immediately and declares the surviving player the winner; if both survive the 3 minutes, the player with the higher score wins.

### Controls
- **Move:** `W A S D` or Arrow Keys
- **Aim:** Mouse Cursor
- **Shoot:** Left Mouse Button or `Space`
- **Restart Match (after Game Over):** `R`
- **Authority / Cheat Test Keys (for verification):**
  - `G` — Attempts direct client write `Player1Score.Value = 99` (no RPC)
  - `T` — Attempts direct local teleport to `(0, 0)` (no RPC)
  - `X` — Attempts rapid-fire spam (10 shoot RPCs in 1 frame)

---

## How to Run (Step-by-Step)

### Part A — Dedicated Server (`dedicated` branch)
1. Switch to the dedicated branch:
   ```bash
   git checkout dedicated
   ```
2. Open the project folder in **Unity `6000.3.2f1`** and open `Assets/Scenes/Arena.unity`.
3. **Build & Run the Dedicated Server (PC 1 or separate process):**
   - Go to **File ▸ Build Profiles** (or **Build Settings**), choose **Windows** (or **Dedicated Server**), and click **Build** into a `Builds/Server/` folder.
   - Launch the server executable with `-batchmode -server` (or run normally and click **Start Server** in the top-left HUD).
4. **Join as Player 1 and Player 2 (two computers on the same network):**
   - On each player computer, open the client build (or Unity Editor in Play Mode).
   - Enter the server computer's local IP address (e.g. `192.168.1.X`, or `127.0.0.1` for local testing) in the **IP** field and click **Start Client**.
5. **Verify Authority & 150 ms Latency:**
   - Press `G`, `T`, or `X` on any client — the server refuses all three cheats.
   - Tick **Simulate 150 ms Latency** in the HUD to observe both clients experiencing ~150 ms RTT.

### Part B — Listen Server (`listen` branch)
1. Switch to the listen branch:
   ```bash
   git checkout listen
   ```
2. Open the project in **Unity `6000.3.2f1`** and open `Assets/Scenes/Arena.unity` (verify `ShooterHud` has `Allow Host Mode` checked).
3. **Host (PC 1):** Press Play (or run the build) and click **Start Host**. The host is both the server and Player 1 (RTT = 0 ms).
4. **Guest (PC 2 on the same network):** Enter the host PC's IP address in the **IP** field and click **Start Client**. The guest joins as Player 2.
5. **Verify Host vs Guest Authority & Weak Point:**
   - Guest pressing `G` or `T` is refused; **Host** pressing `G` (`Player1Score = 99`) or `T` succeeds across both screens because the host *is* the server.
   - Tick **Simulate 150 ms Latency** on the host: only the **guest** feels the ~150 ms delay while the host stays at 0 ms.
   - Click **Stop Host** (or close the host window): the guest immediately loses the world (`HOST / SERVER DISCONNECTED`).

---

## Part C — The Same Game, Peer-to-Peer (Design Analysis)

1. **Connect:** In a peer-to-peer version of our Arena Shooter, players cannot connect directly using private LAN IPs across the internet because home routers sit behind Network Address Translation (NAT) and block unsolicited inbound UDP packets. Instead, players discover each other through a signaling/matchmaking service (such as Epic Online Services P2P or a lobby service) using a shared peer ID, perform NAT hole punching (ICE/STUN) for direct connections, and fall back to a cloud TURN relay server when strict symmetric NAT blocks direct routing.

2. **Trust:** Without a central authoritative server, there is no single machine everyone must obey. Each player's computer simulates its own blue sphere and yellow capsule projectiles locally, while shared events—such as which player's bullet destroyed a red enemy sphere, updating the `P1 | P2` scoreboard, and confirming whether a red enemy touched a player to end the match—must be agreed upon by deterministic lockstep simulation or peer consensus where both machines independently verify collisions from replicated inputs.

3. **Cheating:** A cheat that was impossible on a dedicated server becomes trivial in peer-to-peer: a player can modify local memory to ignore enemy contact ("godmode" when a red sphere touches their blue sphere) or falsify score-increment packets claiming their yellow capsules hit enemies that never existed. The other player notices this immediately because their own local simulation sees the red sphere pass straight through the cheater's blue sphere without ending the game, or sees the cheater's `P1`/`P2` score jump without corresponding bullet-enemy collisions on screen.

4. **Latency:** Unlike a listen server where only the guest suffers delay, in peer-to-peer **both players** feel the full network round-trip latency equally when exchanging inputs and collision confirmations. To hide this delay in our fast-paced shooter, we would apply **client-side rollback netcode** (speculatively advancing blue spheres, yellow capsules, and red spheres locally every frame, and rolling back to re-simulate whenever a remote peer's delayed input packet arrives) paired with brief input delay frames.

5. **A player leaves:** Because our game relies on two players competing to survive and outscore each other with no central server holding the match state, if one player closes the game, their peer connection drops immediately. In a 2-player peer-to-peer match, the remaining player cannot continue the competitive round because there is no opponent left and enemy synchronization halts; the session ends and notifies the remaining player that their peer disconnected.

6. **The weak point:** The fundamental weak point of peer-to-peer for this shooter is the **lack of a trusted arbiter**—since both PCs hold full simulation authority over local checks and reveal IP addresses on direct connections, cheating and state desynchronization cannot be completely prevented. We accept this weakness only for casual, private co-op or friend matches because it eliminates dedicated server hosting costs and infrastructure maintenance.

7. **Your choice:** If we sold this Arena Shooter commercially, we would choose a **Dedicated Server** architecture. Because the game tracks competitive scores (`P1` vs `P2`) and features instant-death win conditions, allowing any player to host (`Listen Server`) or trust peers (`P2P`) invites score tampering, speed hacks, and host-advantage latency unfairness; a dedicated server guarantees fair, cheat-resistant matches and consistent hit detection for all players.
