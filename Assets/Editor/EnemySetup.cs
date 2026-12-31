using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class EnemySetup
{
    [MenuItem("Tools/Dungeon RPG/Add Capsule Enemy")]
    public static void AddEnemy()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        FirstPersonController player = Object.FindAnyObjectByType<FirstPersonController>();
        if (player == null)
        {
            EditorUtility.DisplayDialog("Capsule Enemy", "Add the FirstPersonController to your Player first.", "OK");
            return;
        }
        EnemyStateMachine enemy = Object.FindAnyObjectByType<EnemyStateMachine>();
        if (enemy == null)
        {
            GameObject root = new GameObject("Capsule Enemy");
            Undo.RegisterCreatedObjectUndo(root, "Create capsule enemy");
            root.transform.position = player.transform.position + new Vector3(3f, 0f, 3f);
            GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            visual.name = "Capsule Visual";
            Undo.RegisterCreatedObjectUndo(visual, "Create enemy visual");
            visual.transform.SetParent(root.transform, false);
            visual.transform.localPosition = Vector3.up;
            Object.DestroyImmediate(visual.GetComponent<Collider>());
            Directory.CreateDirectory("Assets/Art/Materials");
            AssetDatabase.Refresh();
            const string materialPath = "Assets/Art/Materials/EnemyCapsule.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) shader = Shader.Find("Standard");
                material = new Material(shader);
                material.color = new Color(0.8f, 0.12f, 0.1f);
                AssetDatabase.CreateAsset(material, materialPath);
            }
            visual.GetComponent<Renderer>().sharedMaterial = material;
            enemy = Undo.AddComponent<EnemyStateMachine>(root);
        }
        Undo.RecordObject(enemy, "Assign chase target");
        enemy.Target = player.transform;
        EditorSceneManager.MarkSceneDirty(enemy.gameObject.scene);
        Selection.activeGameObject = enemy.gameObject;
        Debug.Log("ENEMY_SETUP_OK: Capsule enemy targets " + player.name + ". Save the scene, then press Play.");
        ValidatePath();
    }

    [MenuItem("Tools/Dungeon RPG/Validate Enemy Path")]
    public static void ValidatePath()
    {
        EnemyStateMachine enemy = Object.FindAnyObjectByType<EnemyStateMachine>();
        if (enemy == null || enemy.Target == null) return;
        Physics.SyncTransforms();
        var path = new DungeonPathfinder(enemy.transform);
        if (path.Plan(enemy.Target.position, enemy.Target, 2f, 0f))
            Debug.Log("ENEMY_PATH_OK: Custom route to player available.");
        else Debug.LogWarning("No route found. Check floor, spawn and obstacle clearance.");
    }
}
