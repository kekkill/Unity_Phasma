using System.Collections;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// Archive-only arrival and extraction. GameSession still owns evidence validation and results.
public sealed class ArchiveMissionRoute : MonoBehaviour
{
    [SerializeField] private GameSession session;
    [SerializeField] private PlayerInputReader player;
    [SerializeField] private Camera playerCamera;
    [SerializeField] private Door entrance;
    [SerializeField] private BoxCollider entryThreshold;
    [SerializeField] private SafeZone workroom;
    [SerializeField] private Transform curb;
    [SerializeField] private Transform departureCurb;
    [SerializeField] private ArchiveThresholdScare frontExit;
    [SerializeField, Range(0f, 1f)] private float frontScareChance = 0.35f;
    [SerializeField] private AudioClip dispatchReply;
    [Header("Arrival")]
    [SerializeField] private GameObject arrivalStreetPrefab;
    [SerializeField] private Renderer arrivalRoadEnd;
    [SerializeField] private Renderer arrivalRoadAhead;
    [SerializeField] private AudioClip cabinDrive;
    [SerializeField] private GameObject companyCarVisual;
    [SerializeField] private Material cabinTrim;

    private const float PickupDelay = 60f;
    private const float ApproachTime = 3f;
    private const float DriveTime = 8.5f;
    private const float DriveDistance = 52f;
    private static readonly Quaternion PassengerForward = Quaternion.Euler(4f, -5f, 0f);
    private Transform car;
    private ArchiveDriverVisual driver;
    private GameObject arrivalStreet;
    private bool roadEndWasEnabled;
    private bool roadAheadWasEnabled;
    private Camera introCamera;
    private AudioListener playerListener, passengerListener;
    private Light leftHeadlight, rightHeadlight;
    private BoxCollider carBody;
    private AudioSource carAudio;
    private bool introPlaying;
    private bool entranceSealed;
    private bool called;
    private bool carReady;
    private bool leaving;
    private float pickupAt;
    private string message;
    private float messageUntil;
    private Transform PickupCurb => departureCurb != null ? departureCurb : curb;

    public string PhonePrompt => called ? "Машина уже вызвана" : "[E] Позвонить диспетчеру";

    private void Start()
    {
        BuildCar();
        StartCoroutine(Arrive());
    }

    private void Update()
    {
        if (introPlaying || session.HasEnded) return;
        if (!entranceSealed && !called && entryThreshold.bounds.Contains(player.transform.position))
        {
            entranceSealed = true;
            entrance.SetLocked(this, true);
        }

        if (!called || carReady || Time.time < pickupAt - ApproachTime) return;
        float remaining = Mathf.Max(0f, pickupAt - Time.time);
        Transform destination = PickupCurb;
        car.SetPositionAndRotation(destination.position - destination.forward * (remaining * 4f), destination.rotation);
        if (!car.gameObject.activeSelf)
        {
            car.gameObject.SetActive(true);
            PlayCarPass();
        }
        if (remaining > 0f) return;

        carBody.enabled = true;
        carReady = true;
    }

    public void Call(PlayerLifeState life)
    {
        if (life == null || life.Session != session || !workroom.Contains(life.transform.position) || called)
            return;
        if (!session.TryConfirmExtraction(life, out string reason))
        {
            Notify(reason);
            return;
        }

        called = true;
        // The accepted call decides the event once, even if the player tries the door repeatedly.
        bool playScare = frontExit != null && frontScareChance > 0f &&
            (frontScareChance >= 1f || Random.value < frontScareChance);
        if (frontExit != null) frontExit.OnDispatchConfirmed(playScare);
        pickupAt = Time.time + PickupDelay;
        entrance.SetLocked(this, false);
        Notify("We'll be there in one minute.", 5f);
        if (dispatchReply != null) AudioSource.PlayClipAtPoint(dispatchReply, life.transform.position, 0.8f);
    }

    public void BoardCar(PlayerLifeState life)
    {
        if (!carReady || leaving || life == null || !life.IsAlive || life.Session != session) return;
        StartCoroutine(Leave(life));
    }

    private IEnumerator Leave(PlayerLifeState life)
    {
        leaving = true;
        introPlaying = true;
        player.SetGameplayBlocked(this, true);
        carBody.enabled = false;
        SetPassengerView(true);
        Transform destination = PickupCurb;
        yield return MoveCar(destination.position, destination.position + destination.forward * 14f, 2.5f);
        SetPassengerView(false);
        introPlaying = false;
        player.SetGameplayBlocked(this, false);
        if (session.TryExtract(life, out string reason))
        {
            car.gameObject.SetActive(false);
            yield break;
        }
        car.position = destination.position;
        carBody.enabled = true;
        leaving = false;
        Notify(reason);
    }

    private IEnumerator Arrive()
    {
        introPlaying = true;
        player.SetGameplayBlocked(this, true);
        if (arrivalStreetPrefab != null)
        {
            arrivalStreet = Instantiate(arrivalStreetPrefab, curb, false);
            if (arrivalRoadEnd != null)
            {
                roadEndWasEnabled = arrivalRoadEnd.enabled;
                arrivalRoadEnd.enabled = false;
            }
            if (arrivalRoadAhead != null)
            {
                roadAheadWasEnabled = arrivalRoadAhead.enabled;
                arrivalRoadAhead.enabled = false;
            }
        }
        float distance = arrivalStreet != null ? DriveDistance : 8f;
        car.position = curb.position - curb.forward * distance;
        SetPassengerView(true);
        while (MissionFlow.IsLoading) yield return null;
        if (arrivalStreet != null) yield return DrivePastHouses();
        else yield return MoveCar(curb.position - curb.forward * 8f, curb.position, 2.1f);

        Transform view = introCamera.transform;
        Vector3 passengerSeat = view.localPosition;
        const float gestureTime = 1.80f;
        for (float elapsed = 0f; elapsed < gestureTime; elapsed += Time.deltaTime)
        {
            float glance = Mathf.SmoothStep(0f, 1f, elapsed / 0.48f);
            float gesture = Mathf.SmoothStep(0f, 1f, (elapsed - 0.42f) / 0.34f) *
                (1f - Mathf.SmoothStep(0f, 1f, (elapsed - 1.12f) / 0.42f));
            view.localRotation = Quaternion.Slerp(PassengerForward, Quaternion.Euler(8f, -64f, 0f), glance);
            driver?.Pose(0f, glance * (1f - gesture * 0.52f), gesture);
            yield return null;
        }

        // The car mesh has closed doors. Cut to the standing player after
        // the driver gesture so the camera never travels through the bodywork.
        SetPassengerView(false);
        view.SetLocalPositionAndRotation(passengerSeat, PassengerForward);
        driver?.Pose(0f, 0f, 0f);
        introPlaying = false;
        player.SetGameplayBlocked(this, false);
        yield return MoveCar(curb.position, curb.position + curb.forward * 14f, 2.5f);
        car.gameObject.SetActive(false);
        ClearArrivalStreet();
    }

    private IEnumerator DrivePastHouses()
    {
        Transform view = introCamera.transform;
        Vector3 seat = view.localPosition;
        PlayCarPass(cabinDrive);
        for (float elapsed = 0f; elapsed < DriveTime; elapsed += Time.deltaTime)
        {
            float time = elapsed / DriveTime;
            float brake = Mathf.InverseLerp(0.65f, 1f, time);
            // Integrate a steady cruise speed followed by a linear reduction to zero.
            float distance = (time - 0.175f * brake * brake) / 0.825f;
            float roll = Mathf.Sin(elapsed * 4.1f) * (1f - brake);
            float glance = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.12f, 0.31f, time)) *
                (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.56f, 0.90f, time)));
            car.position = curb.position - curb.forward * (DriveDistance * (1f - distance));
            view.localPosition = seat + Vector3.up * (0.008f * roll);
            view.localRotation = PassengerForward * Quaternion.Euler(0.6f * roll, 23f * glance, 0.5f * roll);
            driver?.Pose(3f * roll, 0f, 0f);
            yield return null;
        }
        car.position = curb.position;
        view.SetLocalPositionAndRotation(seat, PassengerForward);
        driver?.Pose(0f, 0f, 0f);
    }

    private void SetPassengerView(bool seated)
    {
        introCamera.enabled = seated;
        playerCamera.enabled = !seated;
        if (playerListener != null)
        {
            playerListener.enabled = !seated;
            passengerListener.enabled = seated;
        }
        leftHeadlight.enabled = seated;
        rightHeadlight.enabled = seated;
    }

    private void ClearArrivalStreet()
    {
        if (arrivalStreet == null) return;
        arrivalStreet.SetActive(false);
        Destroy(arrivalStreet);
        arrivalStreet = null;
        if (arrivalRoadEnd != null) arrivalRoadEnd.enabled = roadEndWasEnabled;
        if (arrivalRoadAhead != null) arrivalRoadAhead.enabled = roadAheadWasEnabled;
    }

    private IEnumerator MoveCar(Vector3 from, Vector3 to, float duration)
    {
        car.position = from;
        PlayCarPass();
        for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
        {
            car.position = Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, elapsed / duration));
            yield return null;
        }
        car.position = to;
    }

    private void BuildCar()
    {
        car = new GameObject("Company car").transform;
        car.SetParent(transform);
        car.SetPositionAndRotation(curb.position, curb.rotation);
        Material dashboardMaterial = cabinTrim;
        if (companyCarVisual != null)
        {
            GameObject shell = Instantiate(companyCarVisual, car, false);
            // The authored prefab assigns the headlamp and tail-lamp materials to
            // slots 4 and 5. Align the imported shell with the route and cabin.
            if (shell.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null &&
                filter.sharedMesh.subMeshCount == 8)
            {
                float front = filter.sharedMesh.GetSubMesh(4).bounds.center.z;
                float rear = filter.sharedMesh.GetSubMesh(5).bounds.center.z;
                if (front < rear) shell.transform.localRotation *= Quaternion.Euler(0f, 180f, 0f);
            }
        }
        else dashboardMaterial = BuildFallbackCar();
        var driverModel = Resources.Load<GameObject>(PlayerBodyVisual.ModelResource);
        if (driverModel != null && dashboardMaterial != null)
            driver = new ArchiveDriverVisual(driverModel, car, dashboardMaterial);

        var dash = new GameObject("Dashboard glow").AddComponent<Light>();
        dash.transform.SetParent(car, false);
        dash.transform.localPosition = new Vector3(-0.18f, 1.33f, 0.32f);
        dash.type = LightType.Point;
        dash.color = new Color(1f, 0.79f, 0.57f);
        dash.intensity = 0.9f;
        dash.range = 1.4f;
        dash.shadows = LightShadows.None;

        leftHeadlight = CreateHeadlight(-0.65f);
        rightHeadlight = CreateHeadlight(0.65f);

        var view = new GameObject("Passenger view").transform;
        view.SetParent(car, false);
        view.SetLocalPositionAndRotation(new Vector3(0.44f, 1.46f, -0.35f), PassengerForward);
        introCamera = view.gameObject.AddComponent<Camera>();
        introCamera.CopyFrom(playerCamera);
        var playerRender = playerCamera.GetUniversalAdditionalCameraData();
        var passengerRender = introCamera.GetUniversalAdditionalCameraData();
        passengerRender.renderPostProcessing = playerRender.renderPostProcessing;
        passengerRender.renderShadows = playerRender.renderShadows;
        passengerRender.antialiasing = playerRender.antialiasing;
        passengerRender.antialiasingQuality = playerRender.antialiasingQuality;
        introCamera.enabled = false;
        introCamera.nearClipPlane = 0.05f;
        introCamera.farClipPlane = 90f;
        // The extra street is outside the bounds of the playable scene's occlusion bake.
        introCamera.useOcclusionCulling = false;
        introCamera.fieldOfView = 70f;
        playerListener = playerCamera.GetComponent<AudioListener>();
        if (playerListener != null)
        {
            view.gameObject.SetActive(false);
            passengerListener = view.gameObject.AddComponent<AudioListener>();
            passengerListener.enabled = false;
            view.gameObject.SetActive(true);
        }
        carBody = car.gameObject.AddComponent<BoxCollider>();
        carBody.center = new Vector3(0f, 0.92f, 0f);
        carBody.size = companyCarVisual != null ? new Vector3(2.2f, 1.84f, 4.52f) : new Vector3(1.9f, 1.84f, 4.38f);
        carBody.enabled = false;
        car.gameObject.AddComponent<ArchiveRouteInteraction>().BindCar(this);
    }

    private Material BuildFallbackCar()
    {
        Color body = new Color(0.13f, 0.21f, 0.26f);
        Color seat = new Color(0.15f, 0.16f, 0.17f);
        AddBox("Chassis", car, new Vector3(0, 0.48f, 0), new Vector3(1.85f, 0.55f, 4.1f), body);
        AddBox("Bonnet", car, new Vector3(0, 0.81f, 1.15f), new Vector3(1.85f, 0.34f, 1.7f), body);
        AddBox("Roof", car, new Vector3(0, 1.92f, -0.37f), new Vector3(1.85f, 0.12f, 2.0f), body);
        AddBox("Left cabin post", car, new Vector3(-0.85f, 1.36f, 0.62f), new Vector3(0.12f, 1.04f, 0.12f), body);
        AddBox("Right cabin post", car, new Vector3(0.85f, 1.36f, 0.62f), new Vector3(0.12f, 1.04f, 0.12f), body);
        AddBox("Seat backs", car, new Vector3(0, 1.17f, -0.82f), new Vector3(1.53f, 0.78f, 0.25f), seat);
        var dashboard = RuntimeVisuals.Primitive(PrimitiveType.Cube, car,
            new Vector3(0f, 0.98f, 0.49f), new Vector3(1.63f, 0.19f, 0.32f), seat);
        dashboard.name = "Dashboard";
        for (int side = -1; side <= 1; side += 2)
        for (int axle = -1; axle <= 1; axle += 2)
        {
            var wheel = RuntimeVisuals.Primitive(PrimitiveType.Cylinder, car,
                new Vector3(side * 0.93f, 0.35f, axle * 1.3f), new Vector3(0.65f, 0.14f, 0.65f), seat);
            wheel.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        }
        return dashboard.GetComponent<Renderer>().sharedMaterial;
    }

    private Light CreateHeadlight(float side)
    {
        var light = new GameObject("Dipped headlight").AddComponent<Light>();
        light.transform.SetParent(car, false);
        light.transform.SetLocalPositionAndRotation(new Vector3(side, 0.72f, 2.23f), Quaternion.Euler(6f, 0f, 0f));
        light.type = LightType.Spot;
        light.color = new Color(1f, 0.88f, 0.73f);
        light.intensity = 26f;
        light.range = 23f;
        light.spotAngle = 62f;
        light.innerSpotAngle = 25f;
        light.shadows = LightShadows.None;
        light.enabled = false;
        return light;
    }

    private void PlayCarPass(AudioClip clip = null)
    {
        var world = WorldAudio.Instance;
        if (world == null || world.Profile == null) return;
        if (clip == null) clip = world.Profile.Clip(SoundCue.CarPass);
        if (clip == null) return;

        if (carAudio == null)
        {
            carAudio = world.CreateSource(car, "Company car movement");
            carAudio.minDistance = 2f;
            carAudio.maxDistance = 26f;
        }
        carAudio.spatialBlend = introPlaying ? 0f : 1f;
        carAudio.volume = world.Profile.MasterVolume * (introPlaying ? 0.32f : 0.62f);
        carAudio.Stop();
        carAudio.clip = clip;
        carAudio.Play();
    }

    private static void AddBox(string name, Transform root, Vector3 at, Vector3 size, Color color)
    {
        RuntimeVisuals.Primitive(PrimitiveType.Cube, root, at, size, color).name = name;
    }

    private void Notify(string text, float duration = 4f)
    {
        message = text;
        messageUntil = Time.time + duration;
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        if (carAudio != null) carAudio.Stop();
        if (player != null) player.SetGameplayBlocked(this, false);
        if (introPlaying && introCamera != null && playerCamera != null) SetPassengerView(false);
        ClearArrivalStreet();
    }

    private void OnGUI()
    {
        if (introPlaying || session.HasEnded || (frontExit != null && frontExit.IsPlaying)) return;
        string objective;
        if (frontExit != null && frontExit.NeedsFrontExitCheck)
            objective = "Диспетчер принял вызов. Проверьте парадную дверь.";
        else if (carReady)
            objective = departureCurb != null ? "Машина у погрузочной. Выйдите через служебную дверь." : "Машина у обочины. Подойдите и нажмите E.";
        else if (called)
            objective = $"Машина прибудет через {Mathf.CeilToInt(Mathf.Max(0f, pickupAt - Time.time))} с.";
        else
            objective = entranceSealed ? "Соберите улики, выберите тип (J) и позвоните из рабочей комнаты." :
                "Войдите в дом через парадную дверь.";
        GUI.Box(new Rect(15f, 15f, 496f, 34f), objective);
        if (Time.time < messageUntil)
            GUI.Box(new Rect((Screen.width - 540f) / 2f, Screen.height - 105f, 540f, 35f), message);
    }
}
