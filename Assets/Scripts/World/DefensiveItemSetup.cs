using UnityEngine;

// Spawns the defensive items selected for the mission.
public class DefensiveItemSetup : MonoBehaviour
{
    [SerializeField] private MissionSceneSetup missionSetup;
    [SerializeField] private Vector3 crossPosition = new Vector3(-6f, 0.05f, 1.6f);
    [SerializeField] private Vector3 saltPosition = new Vector3(-5.2f, 0.05f, 1.6f);
    [SerializeField] private Mesh crossUpright;
    [SerializeField] private Mesh crossBeam;
    [SerializeField] private Material crossWood;
    [SerializeField] private Material crossBrass;
    [SerializeField] private Mesh saltMesh;
    [SerializeField] private Material saltMaterial;

    private void Awake()
    {
        if (missionSetup == null || missionSetup.UsesCarriedEquipment || missionSetup.Includes(EquipmentId.Cross)) CreateCross();
        if (missionSetup == null || missionSetup.UsesCarriedEquipment || missionSetup.Includes(EquipmentId.Salt)) CreateSalt();
    }
    private void CreateCross()
    {
        bool hasModel = crossUpright != null && crossBeam != null && crossWood != null && crossBrass != null;
        Bounds bounds = new Bounds(new Vector3(0f, 0.42f, 0f), new Vector3(0.55f, 0.84f, 0.12f));
        if (hasModel)
        {
            bounds = crossUpright.bounds;
            bounds.Encapsulate(crossBeam.bounds.min + CrossItem.BeamOffset);
            bounds.Encapsulate(crossBeam.bounds.max + CrossItem.BeamOffset);
            bounds.Expand(0.006f);
        }
        GameObject cross = Item("Cross", crossPosition, bounds.size, bounds.center);
        var protection = cross.AddComponent<CrossItem>();
        if (hasModel) protection.FitModel(crossUpright, crossBeam, crossWood, crossBrass);
        missionSetup?.RegisterCreatedEquipment(EquipmentId.Cross, cross);
    }
    private void CreateSalt()
    {
        bool hasModel = saltMesh != null && saltMaterial != null;
        Bounds bounds = hasModel ? saltMesh.bounds : new Bounds(new Vector3(0f, 0.2f, 0f), new Vector3(0.3f, 0.4f, 0.3f));
        GameObject salt = Item("Salt container", saltPosition, bounds.size, bounds.center);
        salt.AddComponent<SaltContainer>();
        missionSetup?.RegisterCreatedEquipment(EquipmentId.Salt, salt);

        if (hasModel)
        {
            var visual = new GameObject("Salt canister");
            visual.transform.SetParent(salt.transform, false);
            visual.AddComponent<MeshFilter>().sharedMesh = saltMesh;
            visual.AddComponent<MeshRenderer>().sharedMaterial = saltMaterial;
        }
        else
        {
            RuntimeVisuals.Primitive(PrimitiveType.Cylinder, salt.transform, new Vector3(0f, 0.2f, 0f),
                new Vector3(0.25f, 0.2f, 0.25f), Color.white);
        }
    }

    private GameObject Item(string itemName, Vector3 position, Vector3 size, Vector3 center)
    {
        var item = new GameObject(itemName);
        item.transform.position = position;
        // They become scene roots: dropping/placing must not retain a player or setup parent.
        BoxCollider box = item.AddComponent<BoxCollider>();
        box.size = size;
        box.center = center;
        item.AddComponent<Rigidbody>();
        item.AddComponent<PickupItem>();
        return item;
    }
}
