using System;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(PickupItem)), CanEditMultipleObjects]
public sealed class EquipmentGripEditor : Editor
{
    private static readonly (string field, string name)[] Markers =
    {
        ("heldPalmContact", "GripPalm"), ("heldThumbContact", "GripThumb"),
        ("heldIndexContact", "GripIndex"), ("heldMiddleContact", "GripMiddle"),
        ("heldRingContact", "GripRing"), ("heldPinkyContact", "GripPinky")
    };
    private const string ClipboardFormat = "PhasmaEquipmentGrip1";

    [Serializable]
    private sealed class Grip
    {
        public string format;
        public Marker[] markers;
        public bool exactPalmRotation;
    }

    [Serializable]
    private struct Marker
    {
        public bool assigned;
        public Vector3 position;
        public Quaternion rotation;
    }

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        if (targets.Length != 1) return;

        var item = (PickupItem)target;
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Настройка хвата", EditorStyles.boldLabel);
        using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying || item.State != PickupItemState.Held))
        {
            if (GUILayout.Button("Добавить точки из текущего хвата")) CaptureHeld(item);
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Скопировать хват")) Copy(item);
            using (new EditorGUI.DisabledScope(EditorUtility.IsPersistent(item)))
            {
                if (GUILayout.Button("Вставить хват")) Paste(item);
            }
        }
        EditorGUILayout.HelpBox("Поднимите предмет в Play Mode и добавьте точки. Перед выходом скопируйте хват, затем вставьте его в исходный предмет.", MessageType.Info);
    }

    private static Marker ReadMarker(Transform root, Pose pose) => new Marker
    {
        assigned = true,
        position = root.InverseTransformPoint(pose.position),
        rotation = Quaternion.Inverse(root.rotation) * pose.rotation
    };

    private static void CaptureHeld(PickupItem item)
    {
        var body = item.GetComponentInParent<PlayerBodyVisual>();
        if (body == null || !body.TryReadEquipmentGrip(item, out Pose[] contacts))
        {
            EditorUtility.DisplayDialog("Хват предмета", "Покажите предмет в игровом кадре и закройте журнал.", "OK");
            return;
        }

        var grip = new Grip { markers = new Marker[Markers.Length], exactPalmRotation = true };
        for (int i = 0; i < Markers.Length; i++)
            grip.markers[i] = ReadMarker(item.transform, contacts[i]);
        Apply(item, grip, onlyMissing: true);
    }

    private static void Copy(PickupItem item)
    {
        var data = new SerializedObject(item);
        var grip = new Grip
        {
            format = ClipboardFormat, markers = new Marker[Markers.Length],
            exactPalmRotation = data.FindProperty("useExactPalmRotation").boolValue
        };
        for (int i = 0; i < Markers.Length; i++)
        {
            var point = data.FindProperty(Markers[i].field).objectReferenceValue as Transform;
            if (point != null) grip.markers[i] = ReadMarker(item.transform, new Pose(point.position, point.rotation));
        }
        EditorGUIUtility.systemCopyBuffer = JsonUtility.ToJson(grip);
    }

    private static void Paste(PickupItem item)
    {
        Grip grip;
        try { grip = JsonUtility.FromJson<Grip>(EditorGUIUtility.systemCopyBuffer); }
        catch (ArgumentException) { grip = null; }
        if (grip?.format != ClipboardFormat || grip.markers?.Length != Markers.Length)
        {
            EditorUtility.DisplayDialog("Хват предмета", "Сначала нажмите «Скопировать хват» на компоненте Pickup Item.", "OK");
            return;
        }

        Apply(item, grip, onlyMissing: false);
    }

    private static void Apply(PickupItem item, Grip grip, bool onlyMissing)
    {
        const string history = "Edit equipment grip";
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(history);
        var data = new SerializedObject(item);
        bool palmUpdated = false;
        for (int i = 0; i < Markers.Length; i++)
        {
            Marker value = grip.markers[i];
            if (!value.assigned) continue;
            var (field, name) = Markers[i];
            SerializedProperty property = data.FindProperty(field);
            var point = property.objectReferenceValue as Transform;
            if (point == item.transform || (point != null && !point.IsChildOf(item.transform))) point = null;
            if (onlyMissing && point != null) continue;
            if (point == null)
            {
                var created = new GameObject(name);
                Undo.RegisterCreatedObjectUndo(created, history);
                Undo.SetTransformParent(created.transform, item.transform, history);
                point = created.transform;
                point.localScale = Vector3.one;
                property.objectReferenceValue = point;
            }
            Undo.RecordObject(point, history);
            point.SetPositionAndRotation(item.transform.TransformPoint(value.position), item.transform.rotation * value.rotation);
            PrefabUtility.RecordPrefabInstancePropertyModifications(point);
            if (i == 0) palmUpdated = true;
        }
        if (!onlyMissing || palmUpdated)
            data.FindProperty("useExactPalmRotation").boolValue = grip.exactPalmRotation;
        data.ApplyModifiedProperties();
        Undo.CollapseUndoOperations(group);
    }
}
