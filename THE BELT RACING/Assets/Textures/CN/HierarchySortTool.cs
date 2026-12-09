using UnityEngine;
using UnityEditor;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

public class HierarchySortTool : EditorWindow
{
    [MenuItem("Tools/Sort Selected Objects Alphabetically")]
    static void SortSelected()
    {
        GameObject[] selected = Selection.gameObjects;

        if (selected.Length == 0)
        {
            Debug.LogWarning("No objects selected.");
            return;
        }

        // Group by parent so objects stay in their hierarchy groups
        var groups = selected.GroupBy(obj => obj.transform.parent);

        foreach (var group in groups)
        {
            List<GameObject> objects = group
                .OrderBy(obj => obj.name, new NaturalComparer())
                .ToList();

            Undo.RecordObjects(objects.ToArray(), "Sort Hierarchy Objects");

            for (int i = 0; i < objects.Count; i++)
            {
                objects[i].transform.SetSiblingIndex(i);
            }
        }

        Debug.Log("Sorted " + selected.Length + " objects alphabetically.");
    }


    // Natural sorting (1,2,10 instead of 1,10,2)
    class NaturalComparer : IComparer<string>
    {
        public int Compare(string a, string b)
        {
            return Regex.Replace(a, @"\d+", match =>
                match.Value.PadLeft(10, '0'))
                .CompareTo(
                Regex.Replace(b, @"\d+", match =>
                match.Value.PadLeft(10, '0'))
                );
        }
    }
}