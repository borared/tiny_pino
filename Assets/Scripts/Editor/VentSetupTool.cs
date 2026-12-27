using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Editor menu: Tools > Tiny Pino > Set Up Vent Screws.
/// Wires up the unscrew minigame in the open scene:
/// - the screwdriver (the pickupable with CarryUpright) gets Screwdriver,
/// - every object named "screw" or "screw (n)" gets VentScrew (and a collider if it has none),
/// - the vent (an object named "AirVent" or "Vent") gets VentCover, holding those screws.
/// Run it again any time; it only adds what is missing. Undo (Ctrl+Z) removes it. Save the scene afterwards.
/// </summary>
public static class VentSetupTool
{
    private static readonly Regex ScrewName = new(@"^screw( \(\d+\))?$", RegexOptions.IgnoreCase);

    [MenuItem("Tools/Tiny Pino/Set Up Vent Screws")]
    private static void SetUpVentScrews()
    {
        Scene scene = SceneManager.GetActiveScene();
        var all = new List<Transform>();
        foreach (GameObject root in scene.GetRootGameObjects())
            all.AddRange(root.GetComponentsInChildren<Transform>(true));

        Undo.SetCurrentGroupName("Set Up Vent Screws");
        int undoGroup = Undo.GetCurrentGroup();
        var report = new List<string>();

        // Screwdriver
        int screwdrivers = 0;
        foreach (CarryUpright upright in Object.FindObjectsByType<CarryUpright>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (upright.gameObject.scene != scene)
                continue;
            if (upright.GetComponent<Screwdriver>() == null)
                Undo.AddComponent<Screwdriver>(upright.gameObject);
            screwdrivers++;
        }
        report.Add(screwdrivers > 0
            ? $"Screwdriver: {screwdrivers} object(s)"
            : "Screwdriver: none found (add the Screwdriver component to it by hand)");

        // Screws: only the outermost object of each screw model (its mesh child can have the same name).
        var screws = new List<VentScrew>();
        int strays = 0;
        foreach (Transform t in all)
        {
            if (!ScrewName.IsMatch(t.name))
                continue;

            if (HasScrewAncestor(t))
            {
                // Remove a VentScrew an earlier run put on the mesh child.
                if (t.TryGetComponent(out VentScrew stray))
                {
                    Undo.DestroyObjectImmediate(stray);
                    strays++;
                }
                continue;
            }

            GameObject go = t.gameObject;
            BoxCollider box = go.GetComponent<BoxCollider>();
            if (box == null && go.GetComponentInChildren<Collider>() == null)
                box = Undo.AddComponent<BoxCollider>(go);
            if (box != null)
                FitToMesh(box); // so Pino's reach is measured to the screw itself

            VentScrew screw = go.GetComponent<VentScrew>();
            if (screw == null)
            {
                screw = Undo.AddComponent<VentScrew>(go);
                var so = new SerializedObject(screw);
                // The imported screw model runs from its tip (-Y) to its head (+Y), so +Y points out of the cover.
                so.FindProperty("outAxis").vector3Value = Vector3.up;
                // Back out about half the screw's length, whatever size it was scaled to.
                float length = 1.9f * go.transform.lossyScale.y;
                so.FindProperty("backOutDistance").floatValue = length * 0.5f /
                    Mathf.Max(0.0001f, go.transform.parent != null ? go.transform.parent.lossyScale.y : 1f);
                so.ApplyModifiedProperties();
            }
            screws.Add(screw);
        }
        report.Add($"Screws: {screws.Count}" + (strays > 0 ? $" (removed {strays} extra VentScrew from a screw's mesh)" : ""));

        // Vent cover
        Transform vent = all.Find(t => t.name == "AirVent") ?? all.Find(t => t.name == "Vent");
        if (vent == null)
        {
            report.Add("Vent: no object named \"AirVent\" or \"Vent\" found (add VentCover to it by hand)");
        }
        else
        {
            VentCover cover = vent.GetComponent<VentCover>() ?? Undo.AddComponent<VentCover>(vent.gameObject);
            var so = new SerializedObject(cover);
            SerializedProperty list = so.FindProperty("screws");
            list.arraySize = screws.Count;
            for (int i = 0; i < screws.Count; i++)
                list.GetArrayElementAtIndex(i).objectReferenceValue = screws[i];
            // The cover finds its own hinge and tips toward the way the screws come out.
            so.ApplyModifiedProperties();
            report.Add($"Vent: \"{vent.name}\" with {screws.Count} screw(s)");
        }

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(scene);

        string message = string.Join("\n", report) + "\n\nSave the scene (Ctrl+S).";
        Debug.Log("Set Up Vent Screws\n" + message);
        EditorUtility.DisplayDialog("Set Up Vent Screws", message, "OK");
    }

    private static bool HasScrewAncestor(Transform t)
    {
        for (Transform p = t.parent; p != null; p = p.parent)
        {
            if (ScrewName.IsMatch(p.name))
                return true;
        }
        return false;
    }

    /// <summary>Sizes a box collider to the meshes under it (the screw model keeps its mesh on a child).</summary>
    private static void FitToMesh(BoxCollider box)
    {
        Transform root = box.transform;
        bool any = false;
        Bounds local = default;
        foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.sharedMesh == null)
                continue;

            Bounds meshBounds = filter.sharedMesh.bounds;
            Vector3 min = meshBounds.min, max = meshBounds.max;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = new(i % 2 == 0 ? min.x : max.x, (i / 2) % 2 == 0 ? min.y : max.y, i / 4 == 0 ? min.z : max.z);
                Vector3 p = root.InverseTransformPoint(filter.transform.TransformPoint(corner));
                if (!any) { local = new Bounds(p, Vector3.zero); any = true; }
                else local.Encapsulate(p);
            }
        }

        if (!any)
            return;

        Undo.RecordObject(box, "Fit Screw Collider");
        box.center = local.center;
        box.size = local.size;
    }
}
