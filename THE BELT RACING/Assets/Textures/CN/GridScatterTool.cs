using UnityEngine;
using UnityEditor;

public class GridScatterTool : EditorWindow
{
    int columns = 5;
    float spacing = 2f;
    Vector3 startPosition = Vector3.zero;

    [MenuItem("Tools/Grid Scatter Tool")]
    static void Open()
    {
        GetWindow<GridScatterTool>("Grid Scatter");
    }

    void OnGUI()
    {
        GUILayout.Label("Grid Scatter Tool", EditorStyles.boldLabel);

        columns = EditorGUILayout.IntField("Columns", columns);
        spacing = EditorGUILayout.FloatField("Spacing", spacing);

        startPosition = EditorGUILayout.Vector3Field(
            "Start Position",
            startPosition
        );

        GUILayout.Space(10);

        if (GUILayout.Button("Arrange Selected Objects"))
        {
            ArrangeObjects();
        }
    }

    void ArrangeObjects()
    {
        GameObject[] objects = Selection.gameObjects;

        if (objects.Length == 0)
        {
            Debug.LogWarning("No objects selected.");
            return;
        }

        // Sort objects by their order in the Hierarchy
        System.Array.Sort(objects, (a, b) =>
        {
            return a.transform.GetSiblingIndex()
                .CompareTo(b.transform.GetSiblingIndex());
        });

        // Allow undo
        Undo.RecordObjects(objects, "Grid Scatter Objects");

        for (int i = 0; i < objects.Length; i++)
        {
            int x = i % columns;
            int z = i / columns;

            Vector3 position = new Vector3(
                startPosition.x + (x * spacing),
                startPosition.y,
                startPosition.z + (z * spacing)
            );

            objects[i].transform.position = position;
        }

        Debug.Log("Arranged " + objects.Length + " objects in Hierarchy order.");
    }
}