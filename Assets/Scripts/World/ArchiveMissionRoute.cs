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
    [SerializeField] private AudioClip alternateExitReply;
    [Header("Arrival")]
    [SerializeField] private AudioClip arrivalReply;
    [SerializeField] private GameObject arrivalStreetPrefab;
    [SerializeField] private Renderer arrivalRoadEnd;
    [SerializeField] private AudioClip cabinDrive;
    [SerializeField] private GameObject companyCarVisual;
    [SerializeField] private Material cabinTrim;

    [Header("Built-up vehicle")]
    [SerializeField] private Material carPaint;
    [SerializeField] private Material carRubber;
    [SerializeField] private Material carGlass;
    [SerializeField] private Material carChrome;
    [SerializeField] private Material carTailLamp;
    [SerializeField] private Material carHeadLamp;

    private const float PickupDelay = 60f;
    private const float ApproachTime = 3f;
    private const float DriveTime = 8.5f;
    private const float DriveDistance = 52f;
    private static readonly Quaternion PassengerForward = Quaternion.Euler(3f, -8f, 0f);
    private static readonly Vector3 PassengerSeat = new(0.32f, 1.43f, -0.48f);
    private Transform car;
    private ArchiveDriverVisual driver;
    private GameObject arrivalStreet;
    private Transform passengerDoor;
    private Camera introCamera;
    private AudioListener playerListener, passengerListener;
    private Light leftHeadlight, rightHeadlight;
    private BoxCollider carBody;
    private AudioSource carAudio;
    private AudioSource dialogueAudio;
    private string subtitle;
    private float subtitleUntil;
    private GUIStyle subtitleStyle;
    private bool introPlaying;
    private bool entranceSealed;
    private bool called;
    private bool pickupApproaching;
    private bool carReady;
    private bool leaving;
    private float pickupAt;
    private string message;
    private float messageUntil;
    private Transform PickupCurb => departureCurb != null ? departureCurb : curb;

    public string PhonePrompt => called ? "Машина уже вызвана" : "[E] Позвонить диспетчеру";

    private void OnEnable()
    {
        if (frontExit != null) frontExit.AlternateExitNoticed += OnAlternateExitNoticed;
    }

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
        if (!pickupApproaching)
        {
            pickupApproaching = true;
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
        PlayDialogue(dispatchReply, "Dispatch: The car will be there in a minute.");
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
        if (arrivalStreetPrefab != null && arrivalStreet == null)
        {
            // The threshold scare hides the complete front approach in one operation.
            Transform approach = arrivalRoadEnd != null ? arrivalRoadEnd.transform.parent : curb.parent;
            arrivalStreet = Instantiate(arrivalStreetPrefab, curb.position, curb.rotation, approach);
        }
        float distance = arrivalStreet != null ? DriveDistance : 8f;
        car.position = curb.position - curb.forward * distance;
        SetPassengerView(true);
        while (MissionFlow.IsLoading) yield return null;
        if (arrivalStreet != null) yield return DrivePastHouses();
        else yield return MoveCar(curb.position - curb.forward * 8f, curb.position, 2.1f);

        Transform view = introCamera.transform;
        PlayDialogue(arrivalReply, "Driver: So, we are here.");
        float acknowledgementTime = arrivalReply != null ? Mathf.Max(1.60f, arrivalReply.length + 0.12f) : 1.60f;
        for (float elapsed = 0f; elapsed < acknowledgementTime; elapsed += Time.deltaTime)
        {
            float glance = Mathf.SmoothStep(0f, 1f, elapsed / 0.42f);
            float nod = Mathf.Sin(Mathf.PI * Mathf.InverseLerp(0.54f, 1.18f, elapsed));
            view.localRotation = Quaternion.Slerp(PassengerForward, Quaternion.Euler(3f, -52f, 0f), glance);
            driver?.Pose(0f, glance, nod);
            yield return null;
        }

        yield return StepOut(view);
        SetPassengerView(false);
        driver?.Pose(0f, 0f, 0f);
        introPlaying = false;
        player.SetGameplayBlocked(this, false);

        if (arrivalStreet != null)
        {
            // Keep the car on the persistent street, beyond the nearby façades.
            leftHeadlight.enabled = rightHeadlight.enabled = true;
            yield return MoveCar(curb.position, curb.position + curb.forward * 127f, 15f);
            leftHeadlight.enabled = rightHeadlight.enabled = false;
        }
        else
        {
            yield return MoveCar(curb.position, curb.position + curb.forward * 14f, 2.5f);
            car.gameObject.SetActive(false);
        }
    }

    private IEnumerator StepOut(Transform view)
    {
        Quaternion towardDoor = curb.rotation * Quaternion.Euler(12f, 73f, 0f);
        yield return MoveView(view, car.TransformPoint(new Vector3(0.43f, 1.38f, -0.27f)),
            towardDoor, 0.40f, 0f, 32f);
        yield return MoveView(view, car.TransformPoint(new Vector3(1.13f, 1.31f, -0.22f)),
            towardDoor, 0.56f, 32f, 82f);
        yield return MoveView(view, playerCamera.transform.position, playerCamera.transform.rotation,
            0.64f, 82f, 0f);
    }

    private IEnumerator MoveView(Transform view, Vector3 position, Quaternion rotation, float duration,
        float doorFrom, float doorTo)
    {
        Vector3 from = view.position;
        Quaternion facing = view.rotation;
        for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
        {
            float t = Mathf.SmoothStep(0f, 1f, elapsed / duration);
            view.SetPositionAndRotation(Vector3.Lerp(from, position, t), Quaternion.Slerp(facing, rotation, t));
            SetDoorAngle(Mathf.Lerp(doorFrom, doorTo, t));
            yield return null;
        }
        view.SetPositionAndRotation(position, rotation);
        SetDoorAngle(doorTo);
    }

    private void SetDoorAngle(float degrees)
    {
        if (passengerDoor != null) passengerDoor.localRotation = Quaternion.Euler(0f, -degrees, 0f);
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
        if (seated) introCamera.transform.SetLocalPositionAndRotation(PassengerSeat, PassengerForward);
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
            FitCarShell(shell.transform);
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
        introCamera = view.gameObject.AddComponent<Camera>();
        introCamera.CopyFrom(playerCamera);
        // CopyFrom also copies the source camera transform. Set the cabin pose afterwards.
        view.SetLocalPositionAndRotation(PassengerSeat, PassengerForward);
        var playerRender = playerCamera.GetUniversalAdditionalCameraData();
        var passengerRender = introCamera.GetUniversalAdditionalCameraData();
        passengerRender.renderPostProcessing = playerRender.renderPostProcessing;
        passengerRender.renderShadows = playerRender.renderShadows;
        passengerRender.antialiasing = playerRender.antialiasing;
        passengerRender.antialiasingQuality = playerRender.antialiasingQuality;
        introCamera.enabled = false;
        introCamera.nearClipPlane = 0.05f;
        introCamera.farClipPlane = 220f;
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
        carBody.size = companyCarVisual != null ? new Vector3(2.2f, 1.84f, 4.52f) : new Vector3(2.16f, 1.93f, 4.49f);
        carBody.enabled = false;
        car.gameObject.AddComponent<ArchiveRouteInteraction>().BindCar(this);
    }

    private void FitCarShell(Transform shell)
    {
        if (!shell.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null) return;
        Mesh mesh = filter.sharedMesh;
        Bounds bounds = mesh.bounds;
        if (mesh.subMeshCount == 8 && mesh.GetSubMesh(4).bounds.center.z < mesh.GetSubMesh(5).bounds.center.z)
            shell.localRotation *= Quaternion.Euler(0f, 180f, 0f);

        // Align the imported shell, door leaves and independent cabin rig in metres.
        shell.localScale = new Vector3(2.2f / bounds.size.x, 1.98f / bounds.size.y, 4.56f / bounds.size.z);
        Vector3 floorCenter = new(bounds.center.x, bounds.min.y, bounds.center.z);
        shell.localPosition = -(shell.localRotation * Vector3.Scale(floorCenter, shell.localScale));

        foreach (Transform leaf in shell)
        {
            if (!leaf.TryGetComponent(out MeshFilter door) || door.sharedMesh == null) continue;
            if (car.InverseTransformPoint(leaf.TransformPoint(door.sharedMesh.bounds.center)).x <= 0f) continue;
            passengerDoor = new GameObject("Passenger door hinge").transform;
            passengerDoor.SetParent(car, false);
            passengerDoor.localPosition = new Vector3(0.87f, 0.78f, 0.66f);
            leaf.SetParent(passengerDoor, true);
            break;
        }
    }

    private Material BuildFallbackCar()
    {
        Material paint = carPaint != null ? carPaint : cabinTrim;
        Material rubber = carRubber != null ? carRubber : cabinTrim;
        Material trim = cabinTrim != null ? cabinTrim : paint;
        Material chrome = carChrome != null ? carChrome : paint;
        Part("Floor pan", car, new Vector3(0f, .43f, 0f), new Vector3(1.62f, .22f, 4.02f), rubber);
        Part("Bonnet", car, new Vector3(0f, .78f, 1.35f), new Vector3(1.86f, .38f, 1.58f), paint);
        Part("Rear deck", car, new Vector3(0f, .69f, -1.50f), new Vector3(1.86f, .38f, 1.26f), paint);
        Part("Front bumper", car, new Vector3(0f, .47f, 2.15f), new Vector3(1.94f, .12f, .19f), chrome);
        Part("Rear bumper", car, new Vector3(0f, .46f, -2.15f), new Vector3(1.94f, .12f, .19f), chrome);
        Part("Grille", car, new Vector3(0f, .72f, 2.145f), new Vector3(1.10f, .25f, .042f), rubber);
        for (int i = -4; i <= 4; i++)
            Part("Grille bar", car, new Vector3(.115f * i, .72f, 2.17f), new Vector3(.018f, .21f, .018f), chrome);
        Part("Roof", car, new Vector3(0f, 1.88f, -.34f), new Vector3(1.62f, .10f, 1.47f), paint);
        Part("Dashboard", car, new Vector3(0f, 1.06f, .49f), new Vector3(1.67f, .16f, .40f), trim,
            Quaternion.Euler(-6f, 0f, 0f));
        Part("Centre console", car, new Vector3(0f, .68f, -.18f), new Vector3(.17f, .25f, .94f), trim);
        if (carGlass != null)
        {
            Part("Windscreen", car, new Vector3(0f, 1.48f, .55f), new Vector3(1.56f, .75f, .025f), carGlass,
                Quaternion.Euler(-26f, 0f, 0f));
            Part("Rear window", car, new Vector3(0f, 1.46f, -1.16f), new Vector3(1.56f, .74f, .025f), carGlass,
                Quaternion.Euler(23f, 0f, 0f));
        }

        for (int side = -1; side <= 1; side += 2)
        {
            float x = side * .86f;
            Part("Sill", car, new Vector3(x, .53f, -.05f), new Vector3(.15f, .19f, 2.05f), paint);
            Part("Front fender", car, new Vector3(x, .86f, 1.36f), new Vector3(.21f, .19f, 1.59f), paint);
            Part("Rear fender", car, new Vector3(x, .82f, -1.40f), new Vector3(.21f, .18f, 1.42f), paint);
            Part("Windscreen post", car, new Vector3(side * .8f, 1.47f, .55f), new Vector3(.09f, .83f, .08f),
                paint, Quaternion.Euler(-26f, 0f, 0f));
            Part("Rear post", car, new Vector3(side * .8f, 1.42f, -1.16f), new Vector3(.12f, .88f, .15f),
                paint, Quaternion.Euler(23f, 0f, 0f));
            Part("Cabin centre post", car, new Vector3(side * .83f, 1.44f, -.82f), new Vector3(.085f, .88f, .10f), paint);
            Part("Rear side panel", car, new Vector3(x, .91f, -1.10f), new Vector3(.12f, .51f, .61f), paint);
            Part("Headlamp", car, new Vector3(side * .65f, .77f, 2.15f), new Vector3(.27f, .19f, .055f), carHeadLamp);
            Part("Rear lamp", car, new Vector3(side * .72f, .78f, -2.15f), new Vector3(.23f, .14f, .045f), carTailLamp);

            Part("Seat cushion", car, new Vector3(side * .45f, .63f, -.47f), new Vector3(.56f, .19f, .62f), trim);
            Part("Seat back", car, new Vector3(side * .45f, .99f, -.77f), new Vector3(.55f, .60f, .16f), trim,
                Quaternion.Euler(-12f, 0f, 0f));
            Part("Headrest", car, new Vector3(side * .45f, 1.36f, -.83f), new Vector3(.27f, .18f, .14f), trim);

            var hinge = new GameObject(side > 0 ? "Passenger door hinge" : "Driver door hinge").transform;
            hinge.SetParent(car, false);
            hinge.localPosition = new Vector3(x, .77f, .64f);
            if (side > 0) passengerDoor = hinge;
            Part("Door skin", hinge, new Vector3(0f, .13f, -.70f), new Vector3(.13f, .56f, 1.37f), paint);
            Part("Inner door trim", hinge, new Vector3(-side * .085f, .19f, -.68f), new Vector3(.045f, .38f, 1.24f), trim);
            Part("Door handle", hinge, new Vector3(side * .074f, .36f, -1.07f), new Vector3(.034f, .035f, .16f), chrome);
            Part("Mirror", hinge, new Vector3(side * .16f, .46f, -.07f), new Vector3(.21f, .11f, .095f), paint);

            for (int axle = -1; axle <= 1; axle += 2)
            {
                float z = axle * 1.35f;
                Quaternion axleRotation = Quaternion.Euler(0f, 0f, 90f);
                Part("Tyre", car, new Vector3(side * .93f, .35f, z), new Vector3(.70f, .13f, .70f),
                    rubber, axleRotation, PrimitiveType.Cylinder);
                Part("Hubcap", car, new Vector3(side * 1.066f, .35f, z), new Vector3(.39f, .012f, .39f),
                    chrome, axleRotation, PrimitiveType.Cylinder);
            }
        }
        return trim;
    }

    private static void Part(string name, Transform parent, Vector3 position, Vector3 size, Material material,
        Quaternion? rotation = null, PrimitiveType shape = PrimitiveType.Cube)
    {
        GameObject part = GameObject.CreatePrimitive(shape);
        part.name = name;
        part.transform.SetParent(parent, false);
        part.transform.SetLocalPositionAndRotation(position, rotation ?? Quaternion.identity);
        part.transform.localScale = size;
        Collider collider = part.GetComponent<Collider>();
        collider.enabled = false;
        Destroy(collider);
        if (material != null) part.GetComponent<Renderer>().sharedMaterial = material;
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

    private void Notify(string text, float duration = 4f)
    {
        message = text;
        messageUntil = Time.time + duration;
    }

    private void OnAlternateExitNoticed() =>
        PlayDialogue(alternateExitReply, "Investigator: There must be another exit.");

    private void PlayDialogue(AudioClip clip, string caption)
    {
        if (clip == null) return;
        if (dialogueAudio == null)
        {
            dialogueAudio = gameObject.AddComponent<AudioSource>();
            dialogueAudio.playOnAwake = false;
            dialogueAudio.spatialBlend = 0f;
        }
        dialogueAudio.Stop();
        dialogueAudio.clip = clip;
        dialogueAudio.volume = (WorldAudio.Instance?.Profile?.MasterVolume ?? 1f) * 0.85f;
        dialogueAudio.Play();
        subtitle = caption;
        subtitleUntil = Time.unscaledTime + Mathf.Max(2f, clip.length + 0.2f);
    }

    private void OnDisable()
    {
        if (frontExit != null) frontExit.AlternateExitNoticed -= OnAlternateExitNoticed;
        StopAllCoroutines();
        if (carAudio != null) carAudio.Stop();
        if (dialogueAudio != null) dialogueAudio.Stop();
        subtitleUntil = 0f;
        if (player != null) player.SetGameplayBlocked(this, false);
        SetDoorAngle(0f);
        if (introPlaying && introCamera != null && playerCamera != null) SetPassengerView(false);
        ClearArrivalStreet();
    }

    private void OnGUI()
    {
        if (session.HasEnded) return;
        if (Time.unscaledTime < subtitleUntil)
        {
            subtitleStyle ??= new GUIStyle(GUI.skin.box)
            {
                font = MenuUi.NotebookFont,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = true,
                padding = new RectOffset(14, 14, 8, 8)
            };
            subtitleStyle.fontSize = Mathf.Clamp(Screen.height / 46, 16, 24);
            float width = Mathf.Min(Screen.width - 24f, 600f);
            float height = subtitleStyle.CalcHeight(new GUIContent(subtitle), width);
            GUI.Box(new Rect((Screen.width - width) * 0.5f, Screen.height * 0.78f - height, width, height),
                subtitle, subtitleStyle);
        }
        if (introPlaying || (frontExit != null && frontExit.IsPlaying)) return;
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
