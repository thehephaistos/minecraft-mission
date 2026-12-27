using System;
using System.Collections.Generic;
using MissionSlice;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds the greybox scenes from code, so they can be regenerated at any time:
///   Assets/Scenes/ResumeMenu.unity    the resume menu (build index 0, shown when the build starts)
///   Assets/Scenes/MissionSlice.unity  the mission greybox (build index 1)
/// and writes both into the build settings.
///
/// Menu: MissionSlice > Rebuild Scenes. Command line:
///   Unity -batchmode -quit -projectPath . -executeMethod MissionSliceSceneBuilder.BuildScenes
///
/// Level geometry: the 20 recorded positions come from ResumeCases, the six safe resume points
/// are the "Safe Resume Points" sheet of "Mission Slice Quit Moments Capture.xlsx". Each grounded
/// point stands on a box whose top is at its recorded height; Validate() checks every one and
/// fails the build of the scene if any is off. Loot, chest and enemy positions are PLACEHOLDERS
/// (the capture does not record them), placed near the mission beat they belong to.
/// </summary>
public static class MissionSliceSceneBuilder
{
    public const string MenuScenePath = "Assets/Scenes/ResumeMenu.unity";
    public const string MissionScenePath = "Assets/Scenes/MissionSlice.unity";

    /// <summary>The capture's spawn: RC-01, "Standing at spawn just after the mission intro".</summary>
    public static readonly Vector3 SpawnPosition = new Vector3(-52f, 12f, 4.5f);

    private const float StairRise = 0.5f;
    private const float StairRun = 0.5f;

    // Placeholder placements must keep clear of every recorded position and safe resume point,
    // so nothing is picked up or engaged the moment a case resumes.
    private const float EnemyClearance = 5f;   // MissionEnemy.EngageRadius is 3
    private const float LootClearance = 2.5f;  // MissionLootItem.PickUpRadius is 1.2

    private struct Srp
    {
        public string Id, Name, Zone;
        public Vector3 Position;
    }

    // "Safe Resume Points" sheet, all six rows.
    private static readonly Srp[] SafeResumePoints =
    {
        new Srp { Id = "SRP-01", Name = "Spawn campfire", Zone = "Spawn Meadow", Position = new Vector3(-50f, 12f, 5f) },
        new Srp { Id = "SRP-02", Name = "Rope bridge near anchor", Zone = "Rope Bridge", Position = new Vector3(-14f, 18f, 12f) },
        new Srp { Id = "SRP-03", Name = "Pit A near ledge", Zone = "Pit A", Position = new Vector3(58f, 10f, 22f) },
        new Srp { Id = "SRP-04", Name = "Mineshaft entrance", Zone = "Mineshaft", Position = new Vector3(96f, 4f, 30.5f) },
        new Srp { Id = "SRP-05", Name = "Pit B rim ledge", Zone = "Pit B", Position = new Vector3(132f, 4f, 62f) },
        new Srp { Id = "SRP-06", Name = "Boss Cavern antechamber", Zone = "Boss Cavern", Position = new Vector3(156f, 5.5f, 77f) },
    };

    // Zones are slices along X; the mission runs from the meadow (-X) to the Boss Cavern (+X).
    private static readonly (string name, float xMin, float xMax)[] Zones =
    {
        ("Spawn Meadow", -70f, -19f),
        ("Rope Bridge", -19f, 50f),
        ("Pit A", 50f, 93f),
        ("Mineshaft", 93f, 129.5f),
        ("Pit B", 129.5f, 151f),
        ("Boss Cavern", 151f, 190f),
    };

    // PLACEHOLDER positions (not in the capture), near the matching mission beat.
    private static readonly Vector3[] LootPositions =
    {
        new Vector3(-47f, 12f, 8.5f),    // LOOT-01 iron sword by the spawn campfire (RC-02)
        new Vector3(-21.5f, 12f, 7f),    // LOOT-02 between the meadow chest and the bridge
        new Vector3(-4f, 18f, 16f),      // LOOT-03 on the bridge before the rope knot
        new Vector3(39f, 18f, 20f),      // LOOT-04 by the far bridge tower
        new Vector3(84.5f, 10f, 28f),    // LOOT-05 Pit A far ledge
        new Vector3(108f, 3f, 34f),      // LOOT-06 mineshaft, after the first chest
        new Vector3(118.5f, 2f, 45f),    // LOOT-07 lower mineshaft tunnel
        new Vector3(122f, 2f, 54f),      // LOOT-08 lower mineshaft tunnel
        new Vector3(142f, 4f, 72f),      // LOOT-09 Pit B rim walkway
        new Vector3(165f, 5f, 82f),      // LOOT-10 Boss Cavern, past the gate
    };

    private static readonly Vector3[] ChestPositions =
    {
        new Vector3(-25.5f, 12f, 13f),     // CHEST-01 meadow supply chest by the windmill (RC-04)
        new Vector3(42f, 18f, 22f),        // CHEST-02 tower chest (before RC-08)
        new Vector3(104.8f, 3f, 40.2f),    // CHEST-03 first chest in the mineshaft (RC-13)
        new Vector3(119f, 2f, 52f),        // CHEST-04 lower mineshaft
        new Vector3(123.5f, 2f, 58f),      // CHEST-05 lower mineshaft
        new Vector3(140f, 4f, 72f),        // CHEST-06 Pit B rim chest (before RC-18)
        new Vector3(158.75f, 5.5f, 80.6f), // CHEST-07 antechamber chest (RC-19)
        new Vector3(167f, 5f, 88f),        // CHEST-08 Boss Cavern
    };

    private static readonly Vector3[] EnemyPositions =
    {
        new Vector3(-39f, 12f, 14f),    // ENEMY-01 first meadow zombie
        new Vector3(-30f, 12f, 16f),    // ENEMY-02 second zombie at the meadow fence (RC-03)
        new Vector3(20f, 18f, 21f),     // ENEMY-03 on the bridge
        new Vector3(37f, 18f, 11.5f),   // ENEMY-04 skeleton archer by the far bridge tower (RC-07)
        new Vector3(86f, 10f, 17f),     // ENEMY-05 creeper on the Pit A far ledge (RC-11)
        new Vector3(106f, 3f, 44.5f),   // ENEMY-06 mineshaft
        new Vector3(115f, 2.5f, 38.5f), // ENEMY-07 cave spider by the rails (RC-14)
        new Vector3(111f, 2.5f, 50.5f), // ENEMY-08 cave spider by the rails (RC-14)
        new Vector3(121f, 2f, 46f),     // ENEMY-09 lower mineshaft
        new Vector3(133f, 4f, 71.5f),   // ENEMY-10 zombie guard on the Pit B rim (RC-16, RC-17)
        new Vector3(166f, 5f, 76f),     // ENEMY-11 first boss guard
        new Vector3(177f, 5f, 90f),     // ENEMY-12 second boss guard (RC-20)
    };

    private struct Box
    {
        public string Name;
        public float XMin, XMax, YBottom, YTop, ZMin, ZMax;
        public Color Color;
        public string PitFloor; // pit name when this box is a pit floor
    }

    private static readonly Color Grass = new Color(0.38f, 0.62f, 0.32f);
    private static readonly Color Wood = new Color(0.62f, 0.46f, 0.28f);
    private static readonly Color Stone = new Color(0.55f, 0.55f, 0.58f);
    private static readonly Color DarkStone = new Color(0.38f, 0.38f, 0.44f);
    private static readonly Color PitFloorColor = new Color(0.45f, 0.14f, 0.12f);
    private static readonly Color StairColor = new Color(0.70f, 0.68f, 0.60f);
    private static readonly Color Cavern = new Color(0.42f, 0.36f, 0.50f);

    private static List<Box> LevelBoxes()
    {
        var boxes = new List<Box>();

        // Spawn Meadow, ground at Y 12 (RC-01 to RC-04, SRP-01).
        boxes.Add(B("Meadow", -62f, -19f, 9f, 12f, -6f, 24f, Grass));
        // Stairs from the meadow up to the bridge deck.
        AddStairs(boxes, "MeadowToBridgeStairs", -19f, -1, 18f, 12f, 15f, 23f, 9f);

        // Rope bridge deck at Y 18 (RC-05 to RC-08, SRP-02). Nothing below it.
        boxes.Add(B("RopeBridgeDeck", -19f, 50f, 17.5f, 18f, 8f, 24f, Wood));

        // Pit A: near ledge (RC-09, SRP-03), the open pit with its floor (RC-10 was recorded
        // inside it at Y -6.4), the ledge path along it, the far ledge (RC-11).
        boxes.Add(B("PitA_NearLedge", 50f, 62f, -13f, 10f, 10f, 32f, Stone));
        AddStairs(boxes, "BridgeToPitAStairs", 50f, 1, 18f, 10f, 10f, 16f, 9f);
        boxes.Add(B("PitA_Floor", 62f, 82f, -13f, -12f, 10f, 28f, PitFloorColor, "Pit A"));
        boxes.Add(B("PitA_LedgePath", 62f, 82f, -13f, 10f, 28f, 32f, Stone));
        boxes.Add(B("PitA_FarLedge", 82f, 93f, -13f, 10f, 10f, 32f, Stone));
        boxes.Add(B("PitA_FarLedgeLanding", 82f, 87f, -13f, 10f, 32f, 36f, Stone));
        AddStairs(boxes, "PitAToMineshaftStairs", 87f, 1, 10f, 4f, 32f, 36f, 1f);

        // Mineshaft, stepping down from Y 4 to Y 2 (RC-12 to RC-15, SRP-04).
        boxes.Add(B("Mineshaft_Entrance", 92.5f, 101f, 1f, 4f, 26f, 40f, DarkStone));
        boxes.Add(B("Mineshaft_Step", 101f, 101.5f, 1f, 3.5f, 26f, 44f, StairColor));
        boxes.Add(B("Mineshaft_FirstChestFloor", 101.5f, 109f, 0f, 3f, 30f, 46f, DarkStone));
        boxes.Add(B("Mineshaft_RailDeck", 109f, 117f, 0f, 2.5f, 36f, 52f, DarkStone));
        boxes.Add(B("Mineshaft_LowerTunnel", 117f, 129.5f, 0f, 2f, 42f, 62f, DarkStone));
        boxes.Add(B("Mineshaft_ExitStep1", 128f, 128.5f, 0f, 2.5f, 54f, 62f, StairColor));
        boxes.Add(B("Mineshaft_ExitStep2", 128.5f, 129f, 0f, 3f, 54f, 62f, StairColor));
        boxes.Add(B("Mineshaft_ExitStep3", 129f, 129.5f, 0f, 3.5f, 54f, 62f, StairColor));

        // Pit B: rim (RC-16, SRP-05), the open pit with its floor (RC-17 was recorded inside it
        // at Y -11.2), the walkway round it, the stepping stones beyond (RC-18).
        boxes.Add(B("PitB_Rim", 129.5f, 136f, -19f, 4f, 54f, 74f, Stone));
        boxes.Add(B("PitB_Floor", 136f, 144f, -19f, -18f, 54f, 70f, PitFloorColor, "Pit B"));
        boxes.Add(B("PitB_Walkway", 136f, 144f, -19f, 4f, 70f, 74f, Stone));
        boxes.Add(B("PitB_Stone1", 144f, 144.5f, -19f, 4.5f, 66f, 74f, StairColor));
        boxes.Add(B("PitB_Stone2", 144.5f, 145f, -19f, 5f, 66f, 74f, StairColor));
        boxes.Add(B("PitB_Stone3", 145f, 145.5f, -19f, 5.5f, 66f, 74f, StairColor));
        boxes.Add(B("PitB_SteppingStones", 145.5f, 147.5f, -19f, 6f, 66f, 74f, Stone));

        // Boss Cavern: antechamber at Y 5.5 (RC-19, SRP-06), arena at Y 5 (RC-20).
        boxes.Add(B("BossCavern_Antechamber", 147.5f, 163f, 2f, 5.5f, 64f, 90f, Cavern));
        boxes.Add(B("BossCavern_Arena", 163f, 182f, 2f, 5f, 70f, 98f, Cavern));

        return boxes;
    }

    private static Box B(string name, float xMin, float xMax, float yBottom, float yTop, float zMin, float zMax,
        Color color, string pitFloor = null)
    {
        return new Box
        {
            Name = name, XMin = xMin, XMax = xMax, YBottom = yBottom, YTop = yTop, ZMin = zMin, ZMax = zMax,
            Color = color, PitFloor = pitFloor,
        };
    }

    // Treads between a high floor ending at xStart and a low floor, going in +X or -X.
    private static void AddStairs(List<Box> boxes, string name, float xStart, int direction, float yHigh, float yLow,
        float zMin, float zMax, float yBottom)
    {
        int treads = Mathf.RoundToInt((yHigh - yLow) / StairRise) - 1;
        for (int i = 1; i <= treads; i++)
        {
            float near = xStart + direction * StairRun * (i - 1);
            float far = xStart + direction * StairRun * i;
            boxes.Add(B(name + "_" + i.ToString("00"), Mathf.Min(near, far), Mathf.Max(near, far),
                yBottom, yHigh - StairRise * i, zMin, zMax, StairColor));
        }
    }

    // ------------------------------------------------------------------------------------

    [MenuItem("MissionSlice/Rebuild Scenes")]
    public static void BuildScenes()
    {
        List<Box> boxes = LevelBoxes();
        Validate(boxes);

        System.IO.Directory.CreateDirectory("Assets/Scenes");
        BuildMenuScene();
        BuildMissionScene(boxes);

        EditorBuildSettings.scenes = new[]
        {
            new EditorBuildSettingsScene(MenuScenePath, true),
            new EditorBuildSettingsScene(MissionScenePath, true),
        };

        AssetDatabase.SaveAssets();
        Debug.Log("[MissionSliceSceneBuilder] Built " + MenuScenePath + " and " + MissionScenePath
            + " and set the build settings scene list.");
    }

    private static void BuildMenuScene()
    {
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var cameraObject = new GameObject("Menu Camera");
        var camera = cameraObject.AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.07f, 0.08f, 0.10f);
        cameraObject.AddComponent<AudioListener>();
        cameraObject.tag = "MainCamera";

        new GameObject("Resume Menu").AddComponent<ResumeMenu>();

        Save(scene, MenuScenePath);
    }

    private static void BuildMissionScene(List<Box> boxes)
    {
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // ---- light ----
        var lightObject = new GameObject("Sun");
        var sun = lightObject.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.intensity = 1.1f;
        sun.shadows = LightShadows.Soft;
        lightObject.transform.rotation = Quaternion.Euler(52f, -28f, 0f);

        // ---- level geometry: the only colliders in the scene ----
        Transform level = new GameObject("Level").transform;
        foreach (Box box in boxes)
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = box.Name;
            cube.transform.SetParent(level, false);
            cube.transform.position = new Vector3(
                (box.XMin + box.XMax) * 0.5f, (box.YBottom + box.YTop) * 0.5f, (box.ZMin + box.ZMax) * 0.5f);
            cube.transform.localScale = new Vector3(box.XMax - box.XMin, box.YTop - box.YBottom, box.ZMax - box.ZMin);
            cube.AddComponent<GreyboxColor>().color = box.Color;
            if (box.PitFloor != null)
            {
                cube.AddComponent<MissionPitFloor>().pitName = box.PitFloor;
            }
        }

        // ---- zones ----
        Transform zoneRoot = new GameObject("Zones").transform;
        var zones = new List<MissionZoneVolume>();
        foreach ((string name, float xMin, float xMax) in Zones)
        {
            var zoneObject = new GameObject("Zone " + name);
            zoneObject.transform.SetParent(zoneRoot, false);
            zoneObject.transform.position = new Vector3((xMin + xMax) * 0.5f, 0f, 45f);
            var zone = zoneObject.AddComponent<MissionZoneVolume>();
            zone.zoneName = name;
            zone.size = new Vector3(xMax - xMin, 400f, 400f);
            zones.Add(zone);
        }

        // ---- pits: the open drop over each pit floor ----
        var pits = new List<MissionPitVolume>();
        foreach (Box box in boxes)
        {
            if (box.PitFloor == null)
            {
                continue;
            }

            const float top = 40f;
            var pitObject = new GameObject(box.PitFloor + " drop");
            pitObject.transform.SetParent(zoneRoot, false);
            pitObject.transform.position = new Vector3(
                (box.XMin + box.XMax) * 0.5f, (box.YTop + top) * 0.5f, (box.ZMin + box.ZMax) * 0.5f);
            var pit = pitObject.AddComponent<MissionPitVolume>();
            pit.pitName = box.PitFloor;
            pit.size = new Vector3(box.XMax - box.XMin, top - box.YTop, box.ZMax - box.ZMin);
            pits.Add(pit);

            var pitLabelObject = new GameObject(box.PitFloor + " label");
            pitLabelObject.transform.SetParent(pitObject.transform, false);
            pitLabelObject.transform.position = new Vector3(
                (box.XMin + box.XMax) * 0.5f, RimHeight(boxes, box), (box.ZMin + box.ZMax) * 0.5f);
            AddLabel(pitLabelObject, box.PitFloor + " (drop)", 0.5f, new Color(1f, 0.45f, 0.35f));
        }

        // ---- player ----
        var playerObject = new GameObject("Player");
        playerObject.transform.position = SpawnPosition;
        var mission = playerObject.AddComponent<MissionStateMachine>();
        var autosave = playerObject.AddComponent<MissionAutosave>();
        var controller = playerObject.AddComponent<MissionPlayerController>();
        controller.mission = mission;
        controller.pits = pits.ToArray();

        var missionFields = new SerializedObject(mission);
        missionFields.FindProperty("playerTransform").objectReferenceValue = playerObject.transform;
        missionFields.FindProperty("spawnPosition").vector3Value = SpawnPosition;
        missionFields.ApplyModifiedPropertiesWithoutUndo();

        GameObject body = Visual(PrimitiveType.Capsule, "Body", playerObject.transform,
            new Vector3(0f, 0.9f, 0f), new Vector3(0.7f, 0.9f, 0.7f), new Color(0.15f, 0.55f, 0.95f));
        Visual(PrimitiveType.Cube, "Nose", body.transform,
            new Vector3(0f, 0.5f, 0.45f), new Vector3(0.3f, 0.15f, 0.4f), Color.white);
        AddLabel(playerObject, "PLAYER", 2.3f, new Color(0.6f, 0.85f, 1f));

        // ---- safe resume point markers ----
        Transform srpRoot = new GameObject("Safe Resume Points").transform;
        var markers = new List<SafeResumePointMarker>();
        foreach (Srp srp in SafeResumePoints)
        {
            var markerObject = new GameObject(srp.Id + " " + srp.Name);
            markerObject.transform.SetParent(srpRoot, false);
            markerObject.transform.position = srp.Position;
            var marker = markerObject.AddComponent<SafeResumePointMarker>();
            marker.pointId = srp.Id;
            marker.pointName = srp.Name;
            marker.missionZone = srp.Zone;
            markers.Add(marker);

            var green = new Color(0.1f, 1f, 0.45f);
            Visual(PrimitiveType.Cylinder, "Pad", markerObject.transform,
                new Vector3(0f, 0.02f, 0f), new Vector3(1.5f, 0.02f, 1.5f), green);
            Visual(PrimitiveType.Cylinder, "Pole", markerObject.transform,
                new Vector3(0.75f, 1.5f, 0f), new Vector3(0.08f, 1.5f, 0.08f), green);
            Visual(PrimitiveType.Cube, "Flag", markerObject.transform,
                new Vector3(0.75f, 2.8f, 0.3f), new Vector3(0.05f, 0.4f, 0.6f), green);
            AddLabel(markerObject, srp.Id + " " + srp.Name, 3.4f, green);
        }

        // ---- loot (placeholder positions) ----
        Transform lootRoot = new GameObject("Loot (placeholder positions)").transform;
        var loot = new List<MissionLootItem>();
        for (int i = 0; i < MissionStateMachine.LootIds.Length; i++)
        {
            string id = MissionStateMachine.LootIds[i];
            var lootObject = new GameObject(id);
            lootObject.transform.SetParent(lootRoot, false);
            lootObject.transform.position = LootPositions[i];
            var item = lootObject.AddComponent<MissionLootItem>();
            item.lootId = id;
            item.mission = mission;
            item.player = playerObject.transform;

            var yellow = new Color(1f, 0.9f, 0.1f);
            item.visual = new GameObject("Visual");
            item.visual.transform.SetParent(lootObject.transform, false);
            GameObject gem = Visual(PrimitiveType.Cube, "Gem", item.visual.transform,
                new Vector3(0f, 0.7f, 0f), new Vector3(0.5f, 0.5f, 0.5f), yellow);
            gem.transform.localRotation = Quaternion.Euler(45f, 45f, 0f);
            AddLabel(item.visual, id, 1.5f, yellow);
            loot.Add(item);
        }

        // ---- chests (placeholder positions) ----
        Transform chestRoot = new GameObject("Chests (placeholder positions)").transform;
        var chests = new List<MissionChest>();
        for (int i = 0; i < MissionStateMachine.ChestIds.Length; i++)
        {
            string id = MissionStateMachine.ChestIds[i];
            var chestObject = new GameObject(id);
            chestObject.transform.SetParent(chestRoot, false);
            chestObject.transform.position = ChestPositions[i];
            var chest = chestObject.AddComponent<MissionChest>();
            chest.chestId = id;
            chest.mission = mission;
            chest.player = playerObject.transform;

            var brown = new Color(0.55f, 0.33f, 0.12f);
            GameObject chestBody = Visual(PrimitiveType.Cube, "Body", chestObject.transform,
                new Vector3(0f, 0.4f, 0f), new Vector3(1.2f, 0.8f, 0.8f), brown);
            GameObject lid = Visual(PrimitiveType.Cube, "Lid", chestObject.transform,
                new Vector3(0f, 0.9f, 0f), new Vector3(1.2f, 0.2f, 0.8f), new Color(0.35f, 0.2f, 0.08f));
            chest.body = chestBody.GetComponent<GreyboxColor>();
            chest.lid = lid.transform;
            chest.label = AddLabel(chestObject, id + " (closed, E to open)", 1.9f, new Color(1f, 0.75f, 0.4f));
            chests.Add(chest);
        }

        // ---- enemies (placeholder positions) ----
        Transform enemyRoot = new GameObject("Enemies (placeholder positions)").transform;
        var enemies = new List<MissionEnemy>();
        for (int i = 0; i < MissionStateMachine.EnemyIds.Length; i++)
        {
            string id = MissionStateMachine.EnemyIds[i];
            var enemyObject = new GameObject(id);
            enemyObject.transform.SetParent(enemyRoot, false);
            enemyObject.transform.position = EnemyPositions[i];
            var enemy = enemyObject.AddComponent<MissionEnemy>();
            enemy.enemyId = id;
            enemy.mission = mission;
            enemy.player = playerObject.transform;

            var red = new Color(0.9f, 0.15f, 0.15f);
            enemy.visual = new GameObject("Visual");
            enemy.visual.transform.SetParent(enemyObject.transform, false);
            Visual(PrimitiveType.Capsule, "Body", enemy.visual.transform,
                new Vector3(0f, 0.9f, 0f), new Vector3(0.8f, 0.9f, 0.8f), red);
            Visual(PrimitiveType.Cylinder, "Engage radius", enemy.visual.transform,
                new Vector3(0f, 0.02f, 0f), new Vector3(MissionEnemy.EngageRadius * 2f, 0.01f, MissionEnemy.EngageRadius * 2f),
                new Color(0.75f, 0.35f, 0.35f));
            enemy.label = AddLabel(enemyObject, id, 2.3f, new Color(1f, 0.5f, 0.5f));
            enemies.Add(enemy);
        }

        controller.enemies = enemies.ToArray();

        // ---- camera ----
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        var camera = cameraObject.AddComponent<Camera>();
        camera.fieldOfView = 55f;
        camera.farClipPlane = 400f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.53f, 0.72f, 0.90f);
        cameraObject.AddComponent<AudioListener>();
        var follow = cameraObject.AddComponent<MissionFollowCamera>();
        follow.target = playerObject.transform;
        cameraObject.transform.position = SpawnPosition + follow.offset;
        cameraObject.transform.rotation = Quaternion.LookRotation(SpawnPosition + Vector3.up - cameraObject.transform.position);
        controller.forward = new Vector3(-follow.offset.x, 0f, -follow.offset.z).normalized;

        // ---- director and state panel ----
        var directorObject = new GameObject("Mission Director");
        var director = directorObject.AddComponent<MissionSliceDirector>();
        director.mission = mission;
        director.autosave = autosave;
        director.player = controller;
        director.zones = zones.ToArray();
        director.pits = pits.ToArray();
        director.safeResumePoints = markers.ToArray();
        director.loot = loot.ToArray();
        director.chests = chests.ToArray();
        director.enemies = enemies.ToArray();
        var hud = directorObject.AddComponent<MissionHud>();
        hud.director = director;
        hud.worldCamera = camera;

        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.55f, 0.57f, 0.62f);

        Save(scene, MissionScenePath);
    }

    private static void Save(Scene scene, string path)
    {
        if (!EditorSceneManager.SaveScene(scene, path))
        {
            throw new InvalidOperationException("Could not save " + path);
        }
    }

    // A primitive with no collider: only the level boxes may be hit by the player's raycasts.
    private static GameObject Visual(PrimitiveType type, string name, Transform parent, Vector3 localPosition,
        Vector3 localScale, Color color)
    {
        GameObject visual = GameObject.CreatePrimitive(type);
        visual.name = name;
        UnityEngine.Object.DestroyImmediate(visual.GetComponent<Collider>());
        visual.transform.SetParent(parent, false);
        visual.transform.localPosition = localPosition;
        visual.transform.localScale = localScale;
        visual.AddComponent<GreyboxColor>().color = color;
        return visual;
    }

    private static MissionLabel AddLabel(GameObject target, string text, float height, Color color)
    {
        var label = target.AddComponent<MissionLabel>();
        label.text = text;
        label.height = height;
        label.color = color;
        return label;
    }

    private static float RimHeight(List<Box> boxes, Box pitFloor)
    {
        float rim = pitFloor.YTop;
        foreach (Box box in boxes)
        {
            bool touches = box.XMax >= pitFloor.XMin && box.XMin <= pitFloor.XMax
                && box.ZMax >= pitFloor.ZMin && box.ZMin <= pitFloor.ZMax;
            if (touches && box.PitFloor == null)
            {
                rim = Mathf.Max(rim, box.YTop);
            }
        }

        return rim;
    }

    // ------------------------------------------------------------------------------------
    // Layout checks, on the box list (no physics needed). Any failure stops the scene build.

    private static void Validate(List<Box> boxes)
    {
        var problems = new List<string>();
        var keepClear = new List<(string name, Vector3 position)>();

        foreach (ResumeCase resumeCase in ResumeCases.All)
        {
            QuitMoment quit = resumeCase.Quit;
            float? top = TopUnder(boxes, quit.Position.x, quit.Position.z, out Box under);
            bool midAir = quit.MotionState == "Jumping" || quit.MotionState == "Falling";

            if (!midAir && (top == null || Mathf.Abs(top.Value - quit.Position.y) > 1e-4f))
            {
                problems.Add(quit.Id + ": recorded at Y " + quit.Position.y + " but the ground there is " + Show(top));
            }

            if (midAir && (top == null || top.Value > quit.Position.y - 1f))
            {
                problems.Add(quit.Id + ": recorded mid-air at Y " + quit.Position.y + " but the ground below is " + Show(top));
            }

            if (quit.MotionState == "Falling" && under.PitFloor != quit.MissionZone)
            {
                problems.Add(quit.Id + ": falling in " + quit.MissionZone + " but the raw position is not over that pit's floor");
            }

            // Where the case resumes must be solid ground at exactly that height.
            Vector3 resume = resumeCase.Expected.Position;
            float? resumeTop = TopUnder(boxes, resume.x, resume.z, out Box _);
            if (resumeTop == null || Mathf.Abs(resumeTop.Value - resume.y) > 1e-4f)
            {
                problems.Add(quit.Id + ": resumes at Y " + resume.y + " but the ground there is " + Show(resumeTop));
            }

            if (ZoneOf(quit.Position) != quit.MissionZone)
            {
                problems.Add(quit.Id + ": recorded zone " + quit.MissionZone + " but the scene zone is " + ZoneOf(quit.Position));
            }

            keepClear.Add((quit.Id, quit.Position));
            keepClear.Add((quit.Id + " resume", resume));
        }

        foreach (Srp srp in SafeResumePoints)
        {
            float? top = TopUnder(boxes, srp.Position.x, srp.Position.z, out Box _);
            if (top == null || Mathf.Abs(top.Value - srp.Position.y) > 1e-4f)
            {
                problems.Add(srp.Id + ": at Y " + srp.Position.y + " but the ground there is " + Show(top));
            }

            if (ZoneOf(srp.Position) != srp.Zone)
            {
                problems.Add(srp.Id + ": zone " + srp.Zone + " but the scene zone is " + ZoneOf(srp.Position));
            }

            keepClear.Add((srp.Id, srp.Position));
        }

        if (SafeResumePoints[2].Position != MissionResume.PitASafePoint
            || SafeResumePoints[4].Position != MissionResume.PitBSafePoint)
        {
            problems.Add("SRP-03 / SRP-05 differ from MissionResume.PitASafePoint / PitBSafePoint");
        }

        float? spawnTop = TopUnder(boxes, SpawnPosition.x, SpawnPosition.z, out Box _);
        if (spawnTop == null || Mathf.Abs(spawnTop.Value - SpawnPosition.y) > 1e-4f)
        {
            problems.Add("spawn: no ground at its height");
        }

        keepClear.Add(("spawn", SpawnPosition));

        CheckPlaced(boxes, problems, keepClear, "LOOT", LootPositions, MissionStateMachine.LootIds.Length, LootClearance);
        CheckPlaced(boxes, problems, keepClear, "CHEST", ChestPositions, MissionStateMachine.ChestIds.Length, 0f);
        CheckPlaced(boxes, problems, keepClear, "ENEMY", EnemyPositions, MissionStateMachine.EnemyIds.Length, EnemyClearance);

        if (problems.Count > 0)
        {
            throw new InvalidOperationException("MissionSlice layout check failed:\n" + string.Join("\n", problems.ToArray()));
        }

        Debug.Log("[MissionSliceSceneBuilder] Layout check passed: ground under all 20 recorded positions, their resume "
            + "positions and SRP-01 to SRP-06; placeholders clear of them.");
    }

    private static void CheckPlaced(List<Box> boxes, List<string> problems, List<(string name, Vector3 position)> keepClear,
        string kind, Vector3[] positions, int expectedCount, float clearance)
    {
        if (positions.Length != expectedCount)
        {
            problems.Add(kind + ": " + positions.Length + " positions for " + expectedCount + " ids");
            return;
        }

        for (int i = 0; i < positions.Length; i++)
        {
            string name = kind + "-" + (i + 1).ToString("00");
            float? top = TopUnder(boxes, positions[i].x, positions[i].z, out Box _);
            if (top == null || Mathf.Abs(top.Value - positions[i].y) > 1e-4f)
            {
                problems.Add(name + ": placed at Y " + positions[i].y + " but the ground there is " + Show(top));
            }

            foreach ((string pointName, Vector3 point) in keepClear)
            {
                if (clearance > 0f && Vector3.Distance(point, positions[i]) < clearance)
                {
                    problems.Add(name + ": only " + Vector3.Distance(point, positions[i]).ToString("F2")
                        + " from " + pointName + " (needs " + clearance + ")");
                }
            }
        }
    }

    private static float? TopUnder(List<Box> boxes, float x, float z, out Box under)
    {
        float? top = null;
        under = default(Box);
        foreach (Box box in boxes)
        {
            if (x >= box.XMin && x <= box.XMax && z >= box.ZMin && z <= box.ZMax && (top == null || box.YTop > top.Value))
            {
                top = box.YTop;
                under = box;
            }
        }

        return top;
    }

    private static string ZoneOf(Vector3 position)
    {
        foreach ((string name, float xMin, float xMax) in Zones)
        {
            if (position.x >= xMin && position.x < xMax)
            {
                return name;
            }
        }

        return "";
    }

    private static string Show(float? value)
    {
        return value == null ? "missing" : value.Value.ToString();
    }
}
