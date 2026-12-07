using System;
using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(-300)]
public class MissionSceneSetup : MonoBehaviour
{
    [Serializable]
    private class EquipmentSpawn
    {
        public EquipmentId id;
        public GameObject item;
    }
    [Serializable]
    private struct ReserveSite
    {
        public Vector3 position;
        public ArchiveReserveZone zone;
        public bool established;
    }
    [SerializeField] private MissionPreparationCatalog catalog;
    [SerializeField] private EquipmentSpawn[] equipment = new EquipmentSpawn[0];
    [SerializeField] private PlayerInventory carriedInventory;
    [SerializeField] private bool equipOnDirectPlay = true;
    [SerializeField] private Vector3[] reservePositions = Array.Empty<Vector3>();
    [SerializeField] private ReserveSite[] archiveReserveSites = Array.Empty<ReserveSite>();
    private readonly List<EquipmentSpawn> createdEquipment = new();
    private MissionLaunchRequest request;
    private EquipmentSpawn[] reserveEquipment;
    private Vector3[] reserveLocations;
    private bool hasLaunchRequest;
    public bool UsesCarriedEquipment => carriedInventory != null;
    public bool UsesVariedReserves => archiveReserveSites.Length > 0;
    public int ReserveCount => reserveEquipment?.Length ?? 0;
    public MissionDifficultyProfile Difficulty => request != null ? request.Difficulty : null;
    public bool Includes(EquipmentId id) => request == null || request.Includes(id);
    private void Awake()
    {
        MissionLaunchRequest selected = MissionFlow.CurrentRequest;
        hasLaunchRequest = selected != null && selected.SceneName == gameObject.scene.name;
        request = hasLaunchRequest ? selected : catalog != null ? catalog.DefaultRequest(gameObject.scene.name) : null;
        if (UsesCarriedEquipment) return;
        foreach (var spawn in equipment)
            if (spawn.item != null) spawn.item.SetActive(Includes(spawn.id));
    }
    public void RegisterCreatedEquipment(EquipmentId id, GameObject item)
    {
        if (UsesCarriedEquipment) createdEquipment.Add(new EquipmentSpawn { id = id, item = item });
    }

    private void Start()
    {
        if (!UsesCarriedEquipment || (!hasLaunchRequest && !equipOnDirectPlay)) return;

        if (UsesVariedReserves)
        {
            PlaceVariedReserves();
            carriedInventory.SelectSlot(0);
            return;
        }

        reserveEquipment = new EquipmentSpawn[reservePositions.Length];
        int reserveIndex = 0;
        foreach (var spawn in equipment)
            AssignEquipment(spawn, ref reserveIndex);
        foreach (var spawn in createdEquipment)
            AssignEquipment(spawn, ref reserveIndex);
        carriedInventory.SelectSlot(0);
    }

    private void AssignEquipment(EquipmentSpawn spawn, ref int reserveIndex)
    {
        if (spawn.item == null || !spawn.item.TryGetComponent(out PickupItem item)) return;
        if (Includes(spawn.id) && carriedInventory.TryAdd(item)) return;
        if (reserveIndex < reservePositions.Length)
        {
            reserveEquipment[reserveIndex] = spawn;
            spawn.item.transform.position = reservePositions[reserveIndex++];
        }
    }

    private void PlaceVariedReserves()
    {
        var reserves = new List<EquipmentSpawn>();
        CollectReserves(equipment, reserves);
        CollectReserves(createdEquipment, reserves);
        var sites = new List<ReserveSite>(archiveReserveSites);
        Shuffle(sites);
        Shuffle(reserves);
        ArchiveReserveZone preferred = Difficulty != null ? Difficulty.PreferredReserveZone : ArchiveReserveZone.Any;
        reserveEquipment = reserves.ToArray();
        reserveLocations = new Vector3[reserveEquipment.Length];
        Physics.SyncTransforms();
        for (int i = 0; i < reserveEquipment.Length; i++)
        {
            GameObject pickup = reserveEquipment[i].item;
            PickupItem item = pickup.GetComponent<PickupItem>();
            int site = FindSite(sites, item, preferred, out Vector3 position);
            if (site >= 0)
            {
                pickup.transform.position = position;
                sites.RemoveAt(site);
            }
            reserveLocations[i] = pickup.transform.position;
            pickup.SetActive(true);
            Physics.SyncTransforms();
        }
    }

    private static void Shuffle<T>(List<T> entries)
    {
        for (int i = entries.Count - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            (entries[i], entries[j]) = (entries[j], entries[i]);
        }
    }

    private void CollectReserves(IEnumerable<EquipmentSpawn> options, List<EquipmentSpawn> reserves)
    {
        foreach (var spawn in options)
        {
            if (spawn.item == null || !spawn.item.TryGetComponent(out PickupItem item)) continue;
            if (Includes(spawn.id) && carriedInventory.TryAdd(item)) continue;
            reserves.Add(spawn);
            spawn.item.SetActive(false);
        }
    }

    private static int FindSite(List<ReserveSite> sites, PickupItem item, ArchiveReserveZone preferred, out Vector3 position)
    {
        if (preferred != ArchiveReserveZone.Any)
        {
            for (int i = 0; i < sites.Count; i++)
                if (sites[i].zone == preferred && TryRestingPosition(sites[i].position, item, out position)) return i;
        }
        for (int i = 0; i < sites.Count; i++)
            if (TryRestingPosition(sites[i].position, item, out position)) return i;

        // The original hand-placed positions remain available if a support ray misses.
        int fallback = sites.FindIndex(site => site.established);
        position = fallback >= 0 ? sites[fallback].position : item.transform.position;
        return fallback;
    }

    private static bool TryRestingPosition(Vector3 anchor, PickupItem item, out Vector3 position)
    {
        position = default;
        int mask = Physics.DefaultRaycastLayers;
        if (!Physics.Raycast(anchor + Vector3.up * 0.28f, Vector3.down, out RaycastHit surface, 0.71f,
            mask, QueryTriggerInteraction.Ignore) || surface.normal.y < 0.9f ||
            surface.collider.GetComponentInParent<PickupItem>() != null ||
            Physics.Raycast(surface.point + Vector3.up * 0.025f, Vector3.up, 0.65f,
                mask, QueryTriggerInteraction.Ignore)) return false;
        Quaternion rotation = item.transform.rotation;
        position = surface.point + Vector3.up * item.PlacementLift;
        Vector3 center = position + rotation * item.PlacementCenter;
        foreach (Collider collider in Physics.OverlapBox(center, item.PlacementHalfSize, rotation, mask, QueryTriggerInteraction.Ignore))
            if (collider != surface.collider) return false;
        return true;
    }

    public bool TryGetReserve(int index, out EquipmentId id, out PickupItem item)
    {
        var spawn = reserveEquipment != null && index >= 0 && index < reserveEquipment.Length
            ? reserveEquipment[index] : null;
        id = spawn != null ? spawn.id : default;
        item = null;
        return spawn != null && spawn.item != null && spawn.item.TryGetComponent(out item);
    }

    public bool TryGetReserveMarker(int index, out EquipmentId id, out Vector3 position)
    {
        position = default;
        if (!TryGetReserve(index, out id, out PickupItem item) || reserveLocations == null ||
            !item.isActiveAndEnabled || item.InventoryOwner != null || item.State != PickupItemState.Dropped)
            return false;
        position = reserveLocations[index];
        return (item.transform.position - position).sqrMagnitude <= 0.36f;
    }

    public string EquipmentName(EquipmentId id)
    {
        if (catalog != null)
            foreach (var option in catalog.Equipment)
                if (option.Id == id) return option.DisplayName;
        return id.ToString();
    }
}
