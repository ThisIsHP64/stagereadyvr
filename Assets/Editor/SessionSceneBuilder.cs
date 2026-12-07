#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using StageReadyVR.Session;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Prepares every venue scene for a configurable session: a SpeakerSpawn where the
/// speaker stands facing the audience, enough extra seat anchors to reach the
/// venue's maximum audience, and an AudiencePopulator that seats the size chosen
/// in the menu. It also puts the menu and the venues in the build. Safe to run
/// again, it replaces only the objects it made.
///
/// Menu: StageReadyVR > Build Session Scenes.
/// Batch: Unity -batchmode -nographics -quit -projectPath . -executeMethod SessionSceneBuilder.BuildAll
/// </summary>
public static class SessionSceneBuilder
{
    public const string MainMenuPath = "Assets/MainMenu.unity";
    public const string SpawnName = "SpeakerSpawn";
    public const string ExtraSeatsName = "AudienceExtraSeats";
    public const string ScreenAnchorName = "SlideScreenAnchor";

    /// <summary>Eye height of a standing adult, for placement that has to assume one.</summary>
    public const float TypicalEyeHeight = 1.65f;

    /// <summary>Slide height the projection screen uses when the room leaves it free.</summary>
    public const float DefaultSlideHeight = 1.8f;

    // the floor search starts this far above the rig so a rig already on the floor still finds it
    const float FloorSearchLift = 0.3f;

    // a wall closer than the usual screen distance plus this margin gets the screen pinned to it
    const float WallMargin = 0.3f;

    // the pinned screen hangs this far in front of the wall so the two never flicker together
    const float ScreenWallGap = 0.05f;

    // the screen stays above the heads of seated listeners and clear of the ceiling
    const float ScreenLowestEdge = 0.8f;
    const float CeilingClearance = 0.1f;

    // the wall behind the speaker is scanned over the screen's height in steps this far apart
    const float ScreenScanStep = 0.2f;

    // columns scanned on each side of the centre line, across the screen's width
    const int ScreenScanColumns = 2;

    // a surface whose normal leans less than this from horizontal counts as a wall
    const float UprightNormalLimit = 0.5f;

    // nothing this close behind the speaker's head can be a wall, since they stand there
    const float MinWallDistance = 0.5f;

    // the ceiling above the screen is looked for this far in front of the wall
    const float CeilingSearchInset = 0.3f;

    public static readonly string[] VenueScenes =
    {
        "Assets/Conference Room 01_V2/Conference Room 01_V2.unity",
        "Assets/Nimikko_UniversityClassroom/Scenes/UniversityClassroom.unity",
        "Assets/Lecture hall_Auditorium/Auditorium.unity"
    };

    const string NpcTag = "AudienceNPC";

    // a chair this close to where the speaker stands is the speaker's own spot, never a listener's
    const float SpeakerClearance = 1.2f;

    // a listener belongs to the chair whose centre is within this distance
    const float OccupiedChairRadius = 0.6f;

    // free chairs copy a listener from the same side of the table, matched within this lateral distance
    const float SameSideTolerance = 0.35f;

    // listeners in one row of an auditorium are within this depth of each other
    const float RowTolerance = 0.4f;

    /// <summary>Teleprompter text height in millimetres, a little larger than the 32 it started at.</summary>
    public const float TeleprompterTextSize = 40f;

    /// <summary>PICO fixed foveated rendering level written to every scene (FoveationLevel.Med).</summary>
    public const int FoveationLevel = 1;

    [MenuItem("StageReadyVR/Build Session Scenes")]
    public static void BuildFromMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        BuildAll();
    }

    public static void BuildAll()
    {
        DashboardBuilder.UpgradePrefab();
        foreach (string path in VenueScenes) Build(path);
        SetBuildScenes();
        Debug.Log("[SessionSceneBuilder] Venue scenes prepared and build scenes set.");
    }

    public static void SetBuildScenes()
    {
        var scenes = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(MainMenuPath, true) };
        scenes.AddRange(VenueScenes.Select(p => new EditorBuildSettingsScene(p, true)));

        // keep any other listed scene, such as the mic test, but out of the build
        foreach (EditorBuildSettingsScene existing in EditorBuildSettings.scenes)
            if (!scenes.Any(s => s.path == existing.path)) scenes.Add(new EditorBuildSettingsScene(existing.path, false));
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    public static void Build(string path)
    {
        var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        Venue venue = VenueCatalog.ForScene(scene.name);
        if (venue == null) throw new System.InvalidOperationException(path + " is not a known venue.");

        var session = Object.FindObjectsOfType<SessionManager>(true).FirstOrDefault();
        if (session == null) throw new System.InvalidOperationException(path + " has no SessionManager.");
        Transform head = session.centerEyeAnchor != null ? session.centerEyeAnchor : Camera.main != null ? Camera.main.transform : null;
        if (head == null) throw new System.InvalidOperationException(path + " has no head camera.");
        Transform rig = head.root;

        var manager = Object.FindObjectsOfType<AudienceManager>(true).FirstOrDefault();
        if (manager == null) throw new System.InvalidOperationException(path + " has no AudienceManager.");
        var seater = Object.FindObjectsOfType<AudienceSeater>(true).FirstOrDefault();

        RemoveRoot(SpawnName);
        RemoveRoot(ExtraSeatsName);
        foreach (AudiencePopulator old in Object.FindObjectsOfType<AudiencePopulator>(true)) Object.DestroyImmediate(old);

        List<Transform> listeners = Object.FindObjectsOfType<Transform>(true)
            .Where(t => t.CompareTag(NpcTag) && !t.name.Contains("(extra "))
            .OrderBy(t => t.GetSiblingIndex()).ToList();

        Transform spawn;
        RemoveRoot(ScreenAnchorName);
        using (var geometry = new SceneGeometry(new[] { rig }.Concat(listeners)))
        {
            spawn = CreateSpawn(rig, head, listeners, seater, geometry, scene.name);
            PlaceSlideScreen(spawn, geometry, scene.name);
        }

        Transform extraSeats = null;
        if (seater == null)
        {
            extraSeats = new GameObject(ExtraSeatsName).transform;
            int needed = venue.MaxAudience - listeners.Count;
            int made = needed > 0 ? AddExtraSeats(extraSeats, spawn, listeners, needed) : 0;
            if (made < needed)
                Debug.LogWarning($"[SessionSceneBuilder] {scene.name}: only {listeners.Count + made} seats for a maximum of {venue.MaxAudience}.");
        }

        // the full detail characters are far too heavy for the headset in numbers
        var library = AssetDatabase.LoadAssetAtPath<AudienceMeshLibrary>(AudienceMeshBuilder.LibraryPath);
        if (library == null) throw new System.InvalidOperationException("Run AudienceMeshBuilder.Build first: " + AudienceMeshBuilder.LibraryPath + " is missing.");
        manager.meshLibrary = library;
        EditorUtility.SetDirty(manager);

        foreach (StageReadyVR.Notes.Teleprompter prompter in Object.FindObjectsOfType<StageReadyVR.Notes.Teleprompter>(true))
            SetFloat(prompter, "fontSize", TeleprompterTextSize);
        ApplyFoveation();

        var populator = manager.gameObject.AddComponent<AudiencePopulator>();
        populator.speakerPoint = spawn;
        populator.extraSeats = extraSeats;
        populator.seater = seater;
        populator.npcTag = NpcTag;

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"[SessionSceneBuilder] {scene.name}: {listeners.Count} placed listeners, " +
                  $"{(extraSeats != null ? extraSeats.childCount : 0)} extra seats, seater {(seater != null ? "yes" : "no")}.");
    }

    static Transform CreateSpawn(Transform rig, Transform head, List<Transform> listeners, AudienceSeater seater,
        SceneGeometry geometry, string sceneName)
    {
        var go = new GameObject(SpawnName);

        // floor tracking adds the user's real eye height to the rig, so the spot and the rig both sit on the floor
        Vector3 searchFrom = new Vector3(head.position.x, rig.position.y + FloorSearchLift, head.position.z);
        if (!geometry.Cast(searchFrom, Vector3.down, 50f, out RaycastHit floor))
            throw new System.InvalidOperationException(sceneName + " has no floor under the speaker.");
        Vector3 position = new Vector3(head.position.x, floor.point.y, head.position.z);
        rig.position = new Vector3(rig.position.x, floor.point.y, rig.position.z);
        EditorUtility.SetDirty(rig);

        // face the middle of the audience, or keep the authored rig heading when there is none
        Vector3 centre = Centroid(listeners.Select(t => t.position));
        if (seater != null && seater.chairParent != null)
            centre = Centroid(seater.chairParent.GetComponentsInChildren<Transform>().Where(t => t.name.StartsWith("Chair_01")).Select(t => t.position));
        Vector3 facing = centre - position;
        facing.y = 0f;
        if (facing.sqrMagnitude < 0.01f) facing = Vector3.ProjectOnPlane(rig.forward, Vector3.up);

        go.transform.SetPositionAndRotation(position, Quaternion.LookRotation(facing.normalized, Vector3.up));
        var spawn = go.AddComponent<SpeakerSpawn>();
        spawn.Configure(rig, head);
        EditorUtility.SetDirty(spawn);
        return go.transform;
    }

    /// <summary>
    /// The slide screen normally appears a set distance behind the speaker. A room
    /// whose back wall is closer would put it outside, so there it is pinned to the
    /// wall instead, sized to fit under the ceiling.
    /// </summary>
    static void PlaceSlideScreen(Transform spawn, SceneGeometry geometry, string sceneName)
    {
        var screen = Object.FindObjectsOfType<StageReadyVR.Presentation.ProjectionScreen>(true).FirstOrDefault();
        if (screen == null) return;

        var so = new SerializedObject(screen);
        float behind = so.FindProperty("distanceBehind").floatValue;
        float above = so.FindProperty("heightAboveHead").floatValue;
        float bezel = so.FindProperty("bezel").floatValue;
        float halfWidth = so.FindProperty("maxSlideWidth").floatValue * 0.5f + bezel;
        SerializedProperty anchorProperty = so.FindProperty("anchor");
        SerializedProperty heightProperty = so.FindProperty("maxSlideHeight");

        Vector3 back = -Flat(spawn.forward).normalized;
        float floorY = spawn.position.y;
        Vector3 eye = spawn.position + Vector3.up * TypicalEyeHeight;
        float reach = behind + WallMargin;
        float ceilingAtSpot = geometry.Cast(spawn.position + Vector3.up * FloorSearchLift, Vector3.up, 50f, out RaycastHit roof)
            ? roof.point.y : float.PositiveInfinity;

        // only what stands where the screen would hang counts, so a desk or lectern below it is ignored
        float half = DefaultSlideHeight * 0.5f + bezel;
        float centre = eye.y + above;
        float nearest = NearestBehind(geometry, spawn.position, back, halfWidth, centre - half, Mathf.Min(centre + half, ceilingAtSpot - 0.05f), reach);
        if (float.IsPositiveInfinity(nearest))
        {
            anchorProperty.objectReferenceValue = null;
            heightProperty.floatValue = DefaultSlideHeight;
            so.ApplyModifiedPropertiesWithoutUndo();
            return;
        }

        // lowering the screen under a ceiling can bring a lower fitting into its span, so the fit is checked once more
        float slideHeight = DefaultSlideHeight;
        Vector3 onWall = eye;
        for (int pass = 0; pass < 2; pass++)
        {
            onWall = eye + back * (nearest - ScreenWallGap);
            // searched a little in front of the wall so a board ledge or wall fitting is not taken for the ceiling
            Vector3 ceilingSearch = eye + back * Mathf.Max(0f, nearest - CeilingSearchInset);
            float top = geometry.Cast(ceilingSearch, Vector3.up, 50f, out RaycastHit ceiling) ? ceiling.point.y - CeilingClearance : float.PositiveInfinity;
            float bottom = floorY + ScreenLowestEdge;
            slideHeight = Mathf.Min(DefaultSlideHeight, top - bottom - 2f * bezel);
            if (slideHeight < 0.5f)
                throw new System.InvalidOperationException(sceneName + ": no room on the wall behind the speaker for the slide screen.");

            // as high as the usual placement, lowered only as far as the ceiling needs
            half = slideHeight * 0.5f + bezel;
            centre = Mathf.Clamp(eye.y + above, bottom + half, top - half);
            float closer = NearestBehind(geometry, spawn.position, back, halfWidth, centre - half, centre + half, reach);
            if (closer >= nearest - 0.001f) break;
            nearest = closer;
        }

        var anchor = new GameObject(ScreenAnchorName).transform;
        // the canvas shows its front to viewers looking along its forward, so it faces the wall like the usual placement
        anchor.SetPositionAndRotation(new Vector3(onWall.x, centre, onWall.z), Quaternion.LookRotation(back, Vector3.up));
        anchorProperty.objectReferenceValue = anchor;
        heightProperty.floatValue = slideHeight;
        so.ApplyModifiedPropertiesWithoutUndo();
        Debug.Log($"[SessionSceneBuilder] {sceneName}: wall {nearest:F2} m behind the speaker, slide screen pinned to it, {slideHeight:F2} m tall.");
    }

    /// <summary>
    /// The closest surface behind the spot over the area the screen would cover, a band
    /// of world heights by the screen's width, or infinity when none is within reach.
    /// </summary>
    static float NearestBehind(SceneGeometry geometry, Vector3 spot, Vector3 back, float halfWidth, float lowY, float highY, float reach)
    {
        Vector3 right = Vector3.Cross(Vector3.up, back).normalized;
        float nearest = float.PositiveInfinity;
        for (int column = -ScreenScanColumns; column <= ScreenScanColumns; column++)
        {
            Vector3 lane = spot + right * (halfWidth * column / ScreenScanColumns);
            for (float y = lowY; ; y = Mathf.Min(y + ScreenScanStep, highY))
            {
                // only an upright face blocks the screen; a grazed ceiling, a table top or a ceiling lip over the speaker's head does not
                if (geometry.Cast(new Vector3(lane.x, y, lane.z), back, reach, out RaycastHit hit) &&
                    Mathf.Abs(hit.normal.y) < UprightNormalLimit && hit.distance > MinWallDistance)
                    nearest = Mathf.Min(nearest, hit.distance);
                if (y >= highY) break;
            }
        }
        return nearest;
    }

    static int AddExtraSeats(Transform parent, Transform spawn, List<Transform> listeners, int needed)
    {
        if (listeners.Count == 0) return 0;
        List<Bounds> chairs = Object.FindObjectsOfType<Renderer>(true)
            .Where(r => r.name.ToLowerInvariant().Contains("chair") && r.bounds.size.x < 1.2f && r.bounds.size.z < 1.2f)
            .Select(r => r.bounds).ToList();

        var poses = chairs.Count > listeners.Count
            ? FreeChairPoses(chairs, spawn, listeners)
            : NextRowPoses(spawn, listeners, needed);

        int made = 0;
        foreach (Pose pose in poses.Take(needed))
        {
            var seat = new GameObject("Seat_" + (++made).ToString("00")).transform;
            seat.SetParent(parent, false);
            seat.SetPositionAndRotation(pose.position, pose.rotation);
        }
        return made;
    }

    // a meeting room: listeners sit at the empty chairs, posed like the listener on the same side of the table
    static List<Pose> FreeChairPoses(List<Bounds> chairs, Transform spawn, List<Transform> listeners)
    {
        var occupied = new Dictionary<int, Transform>();
        foreach (Transform npc in listeners)
        {
            int nearest = Nearest(chairs, npc.position);
            if (nearest >= 0 && Flat(chairs[nearest].center - npc.position).magnitude < OccupiedChairRadius) occupied[nearest] = npc;
        }

        var poses = new List<Pose>();
        for (int i = 0; i < chairs.Count; i++)
        {
            Vector3 c = chairs[i].center;
            if (occupied.ContainsKey(i) || Flat(c - spawn.position).magnitude < SpeakerClearance) continue;

            float lateral = Vector3.Dot(c - spawn.position, spawn.right);
            int match = -1;
            float best = float.MaxValue;
            foreach (KeyValuePair<int, Transform> o in occupied)
            {
                float diff = Mathf.Abs(Vector3.Dot(chairs[o.Key].center - spawn.position, spawn.right) - lateral);
                if (diff < best) { best = diff; match = o.Key; }
            }
            if (match < 0 || best > SameSideTolerance) continue;

            Transform model = occupied[match];
            Vector3 offset = Flat(model.position - chairs[match].center);
            poses.Add(new Pose(new Vector3(c.x + offset.x, model.position.y, c.z + offset.z), model.rotation));
        }
        // nearest chairs first, so a smaller maximum still uses the front of the room
        return poses.OrderBy(p => Flat(p.position - spawn.position).magnitude).ToList();
    }

    // an auditorium: new rows behind the last one, spaced and laid out like the rows already seated
    static List<Pose> NextRowPoses(Transform spawn, List<Transform> listeners, int needed)
    {
        var rows = new List<List<Transform>>();
        foreach (Transform npc in listeners.OrderBy(t => Depth(spawn, t.position)))
        {
            if (rows.Count > 0 && Depth(spawn, npc.position) - Depth(spawn, rows[rows.Count - 1][0].position) < RowTolerance)
                rows[rows.Count - 1].Add(npc);
            else rows.Add(new List<Transform> { npc });
        }

        List<Transform> last = rows[rows.Count - 1];
        float spacing = rows.Count > 1
            ? Depth(spawn, last[0].position) - Depth(spawn, rows[rows.Count - 2][0].position)
            : 1.6f;

        var poses = new List<Pose>();
        for (int r = 1; poses.Count < needed && r <= 10; r++)
            foreach (Transform npc in last.OrderBy(t => Mathf.Abs(Vector3.Dot(t.position - spawn.position, spawn.right))))
            {
                if (poses.Count >= needed) break;
                poses.Add(new Pose(npc.position + Flat(spawn.forward).normalized * spacing * r, npc.rotation));
            }
        return poses;
    }

    static float Depth(Transform spawn, Vector3 p) => Vector3.Dot(p - spawn.position, Flat(spawn.forward).normalized);

    static int Nearest(List<Bounds> chairs, Vector3 p)
    {
        int best = -1;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < chairs.Count; i++)
        {
            float d = Flat(chairs[i].center - p).magnitude;
            if (d < bestDistance) { bestDistance = d; best = i; }
        }
        return best;
    }

    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    static Vector3 Centroid(IEnumerable<Vector3> points)
    {
        Vector3 sum = Vector3.zero;
        int n = 0;
        foreach (Vector3 p in points) { sum += p; n++; }
        return n > 0 ? sum / n : Vector3.zero;
    }

    /// <summary>Turns on fixed foveated rendering on every PICO manager in the open scene.</summary>
    public static void ApplyFoveation()
    {
        foreach (MonoBehaviour behaviour in Object.FindObjectsOfType<MonoBehaviour>(true))
        {
            if (behaviour == null || behaviour.GetType().FullName != "Unity.XR.PXR.PXR_Manager") continue;
            var so = new SerializedObject(behaviour);
            SerializedProperty level = so.FindProperty("foveationLevel");
            if (level == null) continue;
            level.intValue = FoveationLevel;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    static void SetFloat(Object target, string field, float value)
    {
        var so = new SerializedObject(target);
        SerializedProperty property = so.FindProperty(field);
        if (property == null) throw new System.InvalidOperationException(target.GetType().Name + " has no field " + field);
        property.floatValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static void RemoveRoot(string name)
    {
        foreach (GameObject go in Object.FindObjectsOfType<Transform>(true).Where(t => t.parent == null && t.name == name).Select(t => t.gameObject).ToList())
            Object.DestroyImmediate(go);
    }
}
#endif
