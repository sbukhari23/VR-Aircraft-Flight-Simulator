using System.Linq;
using AeroSimVR.Flight;
using UnityEditor;

namespace AeroSimVR.EditorTools
{
    /// <summary>The paint as a drop-down list with names.</summary>
    [CustomEditor(typeof(AircraftLivery))]
    sealed class AircraftLiveryEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            var s = serializedObject.FindProperty("selected"); s.intValue = EditorGUILayout.Popup("Paint", s.intValue, ((AircraftLivery)target).paints.Select(p => p.name).ToArray());
            EditorGUILayout.PropertyField(serializedObject.FindProperty("paints"), true);
            serializedObject.ApplyModifiedProperties();
        }
    }
}
