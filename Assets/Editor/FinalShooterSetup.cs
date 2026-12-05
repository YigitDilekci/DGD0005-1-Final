using System.IO;
using System.Reflection;
using FishNet.Component.Spawning;
using FishNet.Component.Transforming;
using FishNet.Managing;
using FishNet.Managing.Client;
using FishNet.Managing.Object;
using FishNet.Managing.Observing;
using FishNet.Managing.Scened;
using FishNet.Managing.Server;
using FishNet.Managing.Timing;
using FishNet.Managing.Transporting;
using FishNet.Object;
using FishNet.Transporting.Tugboat;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class FinalShooterSetup
{
    private const string ScenePath = "Assets/Scenes/Arena.unity";

    static FinalShooterSetup()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!File.Exists(ScenePath) || File.ReadAllText(ScenePath).Contains("SceneId: 0"))
            {
                SetupArena(allowHostMode: false);
            }
        };
    }

    [MenuItem("Final Shooter/1. Setup Dedicated Server Mode")]
    public static void SetupDedicated() => SetupArena(allowHostMode: false);

    [MenuItem("Final Shooter/2. Setup Listen Server Mode")]
    public static void SetupListen() => SetupArena(allowHostMode: true);

    public static void SetupArena(bool allowHostMode)
    {
        EnsureDir("Assets/Materials");
        EnsureDir("Assets/Prefabs");
        EnsureDir("Assets/Scenes");

        Material groundMat = GetOrCreateMaterial("GroundMat", new Color(0.11f, 0.13f, 0.17f));
        Material wallMat = GetOrCreateMaterial("WallMat", new Color(0.75f, 0.78f, 0.85f));
        Material playerMat = GetOrCreateMaterial("PlayerBlueMat", new Color(0.15f, 0.45f, 1f));
        Material enemyMat = GetOrCreateMaterial("EnemyRedMat", new Color(0.90f, 0.18f, 0.18f));
        Material bulletMat = GetOrCreateMaterial("BulletYellowMat", new Color(1f, 0.86f, 0.12f));

        // 1. Create Bullet Prefab (Yellow forward-facing capsule)
        GameObject bulletPrefab = CreateOrUpdateBulletPrefab(bulletMat);

        // 2. Create Enemy Prefab (Red sphere)
        GameObject enemyPrefab = CreateOrUpdateEnemyPrefab(enemyMat);

        // 3. Create Player Prefab (Blue sphere)
        GameObject playerPrefab = CreateOrUpdatePlayerPrefab(playerMat, bulletPrefab.GetComponent<NetworkObject>());

        // 4. Create Arena Scene
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // Camera (Top-down view of the entire arena)
        GameObject camGo = new GameObject("Main Camera");
        Camera cam = camGo.AddComponent<Camera>();
        camGo.tag = "MainCamera";
        camGo.transform.position = new Vector3(0f, 27f, -5.5f);
        camGo.transform.rotation = Quaternion.Euler(79f, 0f, 0f);
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.06f, 0.07f, 0.10f);
        cam.fieldOfView = 55f;

        // Directional Light
        GameObject lightGo = new GameObject("Directional Light");
        Light light = lightGo.AddComponent<Light>();
        light.type = LightType.Directional;
        light.color = Color.white;
        light.intensity = 1.25f;
        lightGo.transform.rotation = Quaternion.Euler(55f, -25f, 0f);

        // Arena Floor (Wide Plane) & Border Walls
        GameObject arenaRoot = new GameObject("Arena");

        GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Ground";
        ground.transform.SetParent(arenaRoot.transform);
        ground.transform.position = Vector3.zero;
        ground.transform.localScale = new Vector3(4.2f, 1f, 3.4f); // 42 x 34 units
        ground.GetComponent<Renderer>().sharedMaterial = groundMat;

        CreateWall("TopWall", arenaRoot.transform, new Vector3(0f, 0.4f, ArenaConfig.HalfDepth + 0.25f), new Vector3(ArenaConfig.HalfWidth * 2f + 1f, 0.8f, 0.5f), wallMat);
        CreateWall("BottomWall", arenaRoot.transform, new Vector3(0f, 0.4f, -ArenaConfig.HalfDepth - 0.25f), new Vector3(ArenaConfig.HalfWidth * 2f + 1f, 0.8f, 0.5f), wallMat);
        CreateWall("LeftWall", arenaRoot.transform, new Vector3(-ArenaConfig.HalfWidth - 0.25f, 0.4f, 0f), new Vector3(0.5f, 0.8f, ArenaConfig.HalfDepth * 2f), wallMat);
        CreateWall("RightWall", arenaRoot.transform, new Vector3(ArenaConfig.HalfWidth + 0.25f, 0.4f, 0f), new Vector3(0.5f, 0.8f, ArenaConfig.HalfDepth * 2f), wallMat);

        // ArenaGameState
        GameObject gsGo = new GameObject("ArenaGameState");
        gsGo.AddComponent<NetworkObject>();
        gsGo.AddComponent<ArenaGameState>();

        // EnemySpawner
        GameObject spawnerGo = new GameObject("EnemySpawner");
        spawnerGo.AddComponent<NetworkObject>();
        EnemySpawner spawner = spawnerGo.AddComponent<EnemySpawner>();
        SerializedObject spawnerSo = new SerializedObject(spawner);
        spawnerSo.FindProperty("enemyPrefab").objectReferenceValue = enemyPrefab.GetComponent<NetworkObject>();
        spawnerSo.ApplyModifiedProperties();

        // HUD
        GameObject hudGo = new GameObject("Hud");
        ShooterHud hud = hudGo.AddComponent<ShooterHud>();
        SerializedObject hudSo = new SerializedObject(hud);
        hudSo.FindProperty("allowHostMode").boolValue = allowHostMode;
        hudSo.ApplyModifiedProperties();

        // NetworkManager
        GameObject nmGo = new GameObject("NetworkManager");
        NetworkManager nm = nmGo.AddComponent<NetworkManager>();
        SerializedObject nmSo = new SerializedObject(nm);
        SetBool(nmSo, "_runInBackground", true);
        nmSo.ApplyModifiedProperties();

        ServerManager sm = nmGo.AddComponent<ServerManager>();
        sm.SetStartOnHeadless(false);

        nmGo.AddComponent<ClientManager>();

        TransportManager tmgr = nmGo.AddComponent<TransportManager>();
        Tugboat tugboat = nmGo.AddComponent<Tugboat>();
        tugboat.SetPort(7770);
        tugboat.SetClientAddress("127.0.0.1");

        SerializedObject tmgrSo = new SerializedObject(tmgr);
        tmgrSo.FindProperty("Transport").objectReferenceValue = tugboat;
        SerializedProperty simProp = tmgrSo.FindProperty("_latencySimulator");
        if (simProp != null)
        {
            SerializedProperty simHostProp = simProp.FindPropertyRelative("_simulateHost");
            if (simHostProp != null) simHostProp.boolValue = false;
        }
        tmgrSo.ApplyModifiedProperties();

        TimeManager timeMgr = nmGo.AddComponent<TimeManager>();
        timeMgr.SetTickRate(30);

        nmGo.AddComponent<SceneManager>();
        nmGo.AddComponent<ObserverManager>();

        PlayerSpawner playerSpawner = nmGo.AddComponent<PlayerSpawner>();
        playerSpawner.SetPlayerPrefab(playerPrefab.GetComponent<NetworkObject>());

        nmGo.AddComponent<ServerBootstrap>();
        nmGo.AddComponent<ConnectionLogger>();

        // Save Scene & Build Settings
        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

        // Reserialize FishNet NetworkObjects (scene + prefabs) so SceneId and NetworkBehaviours are initialized
        ReserializeFishNetObjects(scene, bulletPrefab, enemyPrefab, playerPrefab);

        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // Refresh FishNet Default Prefabs and bind to NetworkManager
        EditorApplication.ExecuteMenuItem("Tools/Fish-Networking/Utility/Refresh Default Prefabs");
        DefaultPrefabObjects defaultPrefabs = AssetDatabase.LoadAssetAtPath<DefaultPrefabObjects>("Assets/DefaultPrefabObjects.asset");
        if (defaultPrefabs != null)
        {
            nmSo = new SerializedObject(nm);
            nmSo.FindProperty("_spawnablePrefabs").objectReferenceValue = defaultPrefabs;
            nmSo.ApplyModifiedProperties();
            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        Debug.Log($"[FinalShooterSetup] Setup complete! Mode = {(allowHostMode ? "Listen Server" : "Dedicated Server")}");
    }

    private static void ReserializeFishNetObjects(UnityEngine.SceneManagement.Scene scene, params GameObject[] prefabs)
    {
        MethodInfo createSceneId = typeof(NetworkObject).GetMethod(
            "CreateSceneId",
            BindingFlags.Static | BindingFlags.NonPublic,
            null,
            new[] { typeof(UnityEngine.SceneManagement.Scene), typeof(bool), typeof(int).MakeByRefType() },
            null);

        MethodInfo reserializeValues = typeof(NetworkObject).GetMethod(
            "ReserializeEditorSetValues",
            BindingFlags.Instance | BindingFlags.NonPublic,
            null,
            new[] { typeof(bool), typeof(bool) },
            null);

        if (createSceneId != null)
        {
            object[] args = new object[] { scene, true, 0 };
            var sceneNobs = createSceneId.Invoke(null, args) as System.Collections.Generic.List<NetworkObject>;
            if (sceneNobs != null && reserializeValues != null)
            {
                foreach (NetworkObject n in sceneNobs)
                {
                    if (n == null) continue;
                    reserializeValues.Invoke(n, new object[] { true, false });
                    EditorUtility.SetDirty(n);
                }
            }
        }

        if (reserializeValues != null)
        {
            foreach (GameObject prefab in prefabs)
            {
                if (prefab == null) continue;
                NetworkObject nob = prefab.GetComponent<NetworkObject>();
                if (nob == null) continue;
                reserializeValues.Invoke(nob, new object[] { true, false });
                EditorUtility.SetDirty(nob);
                PrefabUtility.SavePrefabAsset(prefab);
            }
        }
    }

    private static GameObject CreateOrUpdateBulletPrefab(Material mat)
    {
        GameObject root = new GameObject("Bullet");
        root.AddComponent<NetworkObject>();
        root.AddComponent<NetworkBullet>();

        NetworkTransform nt = root.AddComponent<NetworkTransform>();
        ConfigureNetworkTransform(nt, syncRotation: true);

        GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        visual.name = "Visual";
        visual.transform.SetParent(root.transform);
        visual.transform.localPosition = Vector3.zero;
        visual.transform.localRotation = Quaternion.Euler(90f, 0f, 0f); // Point forward along +Z
        visual.transform.localScale = new Vector3(0.24f, 0.45f, 0.24f);
        Object.DestroyImmediate(visual.GetComponent<Collider>());
        visual.GetComponent<Renderer>().sharedMaterial = mat;

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, "Assets/Prefabs/Bullet.prefab");
        Object.DestroyImmediate(root);
        return prefab;
    }

    private static GameObject CreateOrUpdateEnemyPrefab(Material mat)
    {
        GameObject root = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        root.name = "Enemy";
        root.transform.localScale = new Vector3(1.1f, 1.1f, 1.1f);
        Object.DestroyImmediate(root.GetComponent<Collider>());
        root.GetComponent<Renderer>().sharedMaterial = mat;

        root.AddComponent<NetworkObject>();
        root.AddComponent<NetworkEnemy>();
        NetworkTransform nt = root.AddComponent<NetworkTransform>();
        ConfigureNetworkTransform(nt, syncRotation: false);

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, "Assets/Prefabs/Enemy.prefab");
        Object.DestroyImmediate(root);
        return prefab;
    }

    private static GameObject CreateOrUpdatePlayerPrefab(Material mat, NetworkObject bulletNob)
    {
        GameObject root = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        root.name = "Player";
        root.transform.localScale = new Vector3(1.1f, 1.1f, 1.1f);
        Object.DestroyImmediate(root.GetComponent<Collider>());
        root.GetComponent<Renderer>().sharedMaterial = mat;

        root.AddComponent<NetworkObject>();
        PlayerShooterController ctrl = root.AddComponent<PlayerShooterController>();
        SerializedObject ctrlSo = new SerializedObject(ctrl);
        ctrlSo.FindProperty("bulletPrefab").objectReferenceValue = bulletNob;
        ctrlSo.ApplyModifiedProperties();

        NetworkTransform nt = root.AddComponent<NetworkTransform>();
        ConfigureNetworkTransform(nt, syncRotation: true);

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, "Assets/Prefabs/Player.prefab");
        Object.DestroyImmediate(root);
        return prefab;
    }

    private static void ConfigureNetworkTransform(NetworkTransform nt, bool syncRotation)
    {
        SerializedObject so = new SerializedObject(nt);
        SetBool(so, "_clientAuthoritative", false); // Strictly Server Authoritative!
        SetInt(so, "_interpolation", 2);
        SetBool(so, "_synchronizeRotation", syncRotation);
        SetBool(so, "_synchronizeScale", false);
        so.ApplyModifiedProperties();
    }

    private static void CreateWall(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
    {
        GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.name = name;
        wall.transform.SetParent(parent);
        wall.transform.position = pos;
        wall.transform.localScale = scale;
        wall.GetComponent<Renderer>().sharedMaterial = mat;
    }

    private static Material GetOrCreateMaterial(string name, Color color)
    {
        string path = $"Assets/Materials/{name}.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            mat = new Material(shader);
            mat.color = color;
            AssetDatabase.CreateAsset(mat, path);
        }
        else
        {
            mat.color = color;
        }
        return mat;
    }

    private static void EnsureDir(string path)
    {
        if (!Directory.Exists(path)) Directory.CreateDirectory(path);
    }

    private static void SetBool(SerializedObject so, string prop, bool value)
    {
        SerializedProperty p = so.FindProperty(prop);
        if (p != null) p.boolValue = value;
    }

    private static void SetInt(SerializedObject so, string prop, int value)
    {
        SerializedProperty p = so.FindProperty(prop);
        if (p != null) p.intValue = value;
    }
}
