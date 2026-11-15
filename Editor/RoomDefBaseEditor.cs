using UnityEditor;
using UnityEngine;

namespace Devlander.RelicEngine.Editor
{
    // Shows a room's layout in a monospaced block and any validation problems under its fields.
    [CustomEditor(typeof(RoomDefBase), true)]
    public class RoomDefBaseEditor : UnityEditor.Editor
    {
        GUIStyle mono;

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            var room = (RoomDefBase)target;
            mono ??= new GUIStyle(EditorStyles.textArea) { font = EditorGUIUtility.Load("Fonts/RobotoMono/RobotoMono-Regular.ttf") as Font };

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Preview", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(string.Join("\n", room.rows ?? new string[0]), mono, GUILayout.Height(18 * RoomGrid.Current.Rows));

            var errors = room.Validate();
            if (errors.Count == 0)
            {
                EditorGUILayout.HelpBox("Layout is valid. Doorways to neighbours are checked on the World asset.", MessageType.Info);
            }
            else
            {
                EditorGUILayout.HelpBox(string.Join("\n", errors), MessageType.Error);
            }
        }
    }

    [CustomEditor(typeof(WorldDefBase), true)]
    public class WorldDefBaseEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var errors = ((WorldDefBase)target).Validate();
            EditorGUILayout.HelpBox(errors.Count == 0 ? "World is valid." : string.Join("\n", errors),
                errors.Count == 0 ? MessageType.Info : MessageType.Error);
        }
    }
}
