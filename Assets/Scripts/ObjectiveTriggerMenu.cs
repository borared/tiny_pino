#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// Adds GameObject > Tiny Pino > Objective Trigger Wall, which drops an invisible
/// trigger wall at the centre of the Scene view, ready to move and resize.
/// </summary>
public static class ObjectiveTriggerMenu
{
    [MenuItem("GameObject/Tiny Pino/Objective Trigger Wall", false, 10)]
    private static void CreateTriggerWall(MenuCommand command)
    {
        var wall = new GameObject("ObjectiveTrigger_StackBoxes");
        var box = wall.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = new Vector3(6f, 6f, 0.5f);
        wall.AddComponent<ObjectiveTrigger>();

        GameObjectUtility.SetParentAndAlign(wall, command.context as GameObject);
        if (command.context == null && SceneView.lastActiveSceneView != null)
            wall.transform.position = SceneView.lastActiveSceneView.pivot;

        Undo.RegisterCreatedObjectUndo(wall, "Create Objective Trigger Wall");
        Selection.activeObject = wall;
    }
}
#endif
