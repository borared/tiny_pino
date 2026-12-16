using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Editor menu: Tools > Tiny Pino > Add Colliders To Scenery.
/// Gives imported furniture and decorations that have no collider at all a mesh collider
/// that matches their shape, so Pino and towed toys bump into them (and Pino can still
/// walk under desks and stand on shelves). Objects that already have any collider,
/// a Rigidbody, or their own collider setup (player, pullable toys) are left alone.
/// Works on the selected objects, or on the whole open scene when nothing is selected.
/// Undo (Ctrl+Z) removes what it added.
/// </summary>
public static class SceneryColliderTool
{
    [MenuItem("Tools/Tiny Pino/Add Colliders To Scenery")]
    private static void AddCollidersToScenery()
    {
        GameObject[] roots = Selection.gameObjects.Length > 0
            ? Selection.gameObjects
            : SceneManager.GetActiveScene().GetRootGameObjects();

        Undo.SetCurrentGroupName("Add Colliders To Scenery");
        int undoGroup = Undo.GetCurrentGroup();
        int objectCount = 0;
        int colliderCount = 0;

        foreach (GameObject root in roots)
        {
            if (!NeedsColliders(root))
                continue;

            int added = 0;
            foreach (MeshFilter meshFilter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (meshFilter.sharedMesh == null || meshFilter.GetComponent<MeshRenderer>() == null)
                    continue;

                MeshCollider meshCollider = Undo.AddComponent<MeshCollider>(meshFilter.gameObject);
                meshCollider.sharedMesh = meshFilter.sharedMesh;
                added++;
            }

            if (added == 0)
                continue;

            objectCount++;
            colliderCount += added;
            EditorSceneManager.MarkSceneDirty(root.scene);
            Debug.Log($"Added {added} mesh collider(s) to {root.name}", root);
        }

        Undo.CollapseUndoOperations(undoGroup);
        Debug.Log(colliderCount > 0
            ? $"Scenery colliders: added {colliderCount} mesh collider(s) to {objectCount} object(s). Save the scene to keep them."
            : "Scenery colliders: nothing needed a collider.");
    }

    private static bool NeedsColliders(GameObject root)
    {
        // Already set up by hand, or moves with physics.
        if (root.GetComponentInChildren<Collider>(true) != null
            || root.GetComponentInChildren<Rigidbody>(true) != null)
            return false;

        // Runs one of the game's own scripts (player, pullable toy, ropes, switches...):
        // those handle their own collision, and some build their meshes at runtime.
        System.Reflection.Assembly gameScripts = typeof(PlayerController).Assembly;
        foreach (MonoBehaviour behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (behaviour != null && behaviour.GetType().Assembly == gameScripts)
                return false;
        }

        return true;
    }
}
