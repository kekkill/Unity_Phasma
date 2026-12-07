using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(PickupItem))]
public class CrossItem : MonoBehaviour
{
    [SerializeField] private bool protectsWhileHeld = true;
    [SerializeField] private bool protectsWhilePlaced = true;
    [SerializeField, Min(0.1f)] private float protectionRadius = 1.8f;
    [SerializeField] private bool broken;
    internal static readonly Vector3 BeamOffset = Vector3.up * 0.255f;
    private PickupItem item;
    private Renderer upright;
    private Renderer beam;
    private static List<CrossItem> active = new List<CrossItem>();
    public bool IsBroken => broken;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetRegistry() { active = new List<CrossItem>(); }
    private void Awake() => item = GetComponent<PickupItem>();

    private void Start()
    {
        if (upright != null) return;
        upright = RuntimeVisuals.Primitive(PrimitiveType.Cube, transform,
            new Vector3(0f, 0.42f, 0f), new Vector3(0.1f, 0.8f, 0.08f), Color.yellow).GetComponent<Renderer>();
        beam = RuntimeVisuals.Primitive(PrimitiveType.Cube, transform,
            new Vector3(0f, 0.57f, 0f), new Vector3(0.55f, 0.1f, 0.08f), Color.yellow).GetComponent<Renderer>();
        UpdateVisual();
    }

    internal void FitModel(Mesh uprightMesh, Mesh beamMesh, Material wood, Material brass)
    {
        upright = AddPart("Cross upright", uprightMesh, Vector3.zero, new[] { wood });
        beam = AddPart("Cross beam", beamMesh, BeamOffset, new[] { wood, brass });
        UpdateVisual();
    }

    private MeshRenderer AddPart(string name, Mesh mesh, Vector3 offset, Material[] materials)
    {
        var part = new GameObject(name);
        part.transform.SetParent(transform, false);
        part.transform.localPosition = offset;
        part.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = part.AddComponent<MeshRenderer>();
        renderer.sharedMaterials = materials;
        return renderer;
    }
    private void OnEnable() { if (!active.Contains(this)) active.Add(this); }
    private void OnDisable() { active.Remove(this); }
    public bool IsActive => !broken && ((protectsWhileHeld && item.State == PickupItemState.Held) ||
        (protectsWhilePlaced && item.State == PickupItemState.Placed));

    public bool TryProtect(GhostProfile profile, float anger)
    {
        if (!IsActive || profile == null || profile.IgnoresCross) return false;
        float chance = profile.GetCrossBreakChance(anger);
        if (chance >= 1f || (chance > 0f && Random.value < chance))
        {
            broken = true;
            UpdateVisual();
        }
        Debug.Log(broken ? "Cross saved the player and broke" : "Cross saved the player and remains intact", this);
        return true; // The attack being blocked is still blocked even when the cross breaks.
    }
    public static bool ProtectPlayer(GhostPerceptionTarget player, GhostProfile profile, float anger)
    {
        foreach (CrossItem cross in active)
        {
            if (cross == null || !cross.IsActive ||
                Vector3.Distance(cross.transform.position, player.transform.position) > cross.protectionRadius) continue;
            Vector3 delta = player.VisionPosition - cross.transform.position;
            RaycastHit[] hits = Physics.RaycastAll(cross.transform.position, delta.normalized,
                delta.magnitude, ~0, QueryTriggerInteraction.Ignore);
            bool blocked = false;
            foreach (RaycastHit hit in hits)
                if (hit.collider.GetComponentInParent<PickupItem>() == null &&
                    hit.collider.GetComponentInParent<GhostPerceptionTarget>() != player) blocked = true;
            if (!blocked && cross.TryProtect(profile, anger)) return true;
        }
        return false;
    }
    private void UpdateVisual()
    {
        if (!broken || upright == null || beam == null) return;
        var scorch = new MaterialPropertyBlock();
        Darken(upright, scorch);
        Darken(beam, scorch);
        beam.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
    }

    private static void Darken(Renderer part, MaterialPropertyBlock block)
    {
        Material[] materials = part.sharedMaterials;
        for (int i = 0; i < materials.Length; i++)
        {
            Material material = materials[i];
            string colorProperty = material.HasProperty("_BaseColor") ? "_BaseColor" : "_Color";
            block.SetColor(colorProperty, material.color * new Color(0.39f, 0.29f, 0.24f, 1f));
            part.SetPropertyBlock(block, i);
            block.Clear();
        }
    }
}
