using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Adds GameObject > Tiny Pino > Checkpoint, which drops a ready-to-use Checkpoint
/// (with trigger, SpawnPoint, and glass display box) at the centre of the Scene view.
/// </summary>
public static class CheckpointMenu
{
    private const string PrefabPath = "Assets/Prefabs/Checkpoint/Checkpoint.prefab";

    [MenuItem("GameObject/Tiny Pino/Checkpoint", false, 11)]
    private static void CreateCheckpoint(MenuCommand command)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        GameObject instance = prefab != null
            ? (GameObject)PrefabUtility.InstantiatePrefab(prefab)
            : CreateFallbackCheckpoint();

        if (instance == null)
            return;

        GameObjectUtility.SetParentAndAlign(instance, command.context as GameObject);

        if (command.context == null && SceneView.lastActiveSceneView != null)
        {
            Vector3 pivot = SceneView.lastActiveSceneView.pivot;
            if (Physics.Raycast(
                pivot + Vector3.up * 20f,
                Vector3.down,
                out RaycastHit hit,
                60f,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore))
            {
                instance.transform.position = hit.point + Vector3.up * (instance.transform.localScale.y * 0.5f);
            }
            else
            {
                instance.transform.position = pivot;
            }
        }

        Undo.RegisterCreatedObjectUndo(instance, "Create Checkpoint");
        EditorSceneManager.MarkSceneDirty(instance.scene);
        Selection.activeObject = instance;
    }

    private static GameObject CreateFallbackCheckpoint()
    {
        GameObject checkpoint = GameObject.CreatePrimitive(PrimitiveType.Cube);
        checkpoint.name = "Checkpoint";
        checkpoint.transform.localScale = new Vector3(8f, 1f, 8f);

        BoxCollider box = checkpoint.GetComponent<BoxCollider>();
        if (box != null)
            box.isTrigger = true;

        GameObject spawnPoint = new GameObject("SpawnPoint");
        spawnPoint.transform.SetParent(checkpoint.transform, false);
        spawnPoint.transform.localPosition = new Vector3(0f, 0.829f, 0f);

        checkpoint.AddComponent<CheckpointTrigger>();
        return checkpoint;
    }
}
