using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Sensors;
using UnityEngine;

public class CrawlerAgent : Agent
{
    [Header("Main Body")]
    public Rigidbody crawlerRigidbody;

    [Header("Leg Settings")]
    public ConfigurableJoint[] UpperJoint;
    public ConfigurableJoint[] LowerJoint;

    [Header("Feet Detection")]
    public Collider[] FeetTrigger;

    private bool[] feetOnGround;

    [Header("Target")]
    public Transform target;
    public float targetSpawnHeight = 0.5f;
    public float targetClearanceRadius = 3f;
    public int maxSpawnAttempts = 100;

    [Header("Episode Settings")]
    public int maxEpisodeSteps = 0;
    public float fallHeight = 0.3f;

    [Header("Standing Settings")]
    [Range(0.1f, 1.5f)]
    public float standingHeightMultiplier = 0.8f;
    public float standingTolerance = 0.15f;

    [Range(0f, 1f)]
    public float uprightDotThreshold = 0.65f;

    [Header("Energy System")]
    public float maxEnergy = 45f;
    public float currentEnergy;
    public float energyDrainPerSecond = 1f;
    public float energyDepletedPenalty = -3f;

    [Header("Rewards")]
    public float collectionReward = 5.0f;
    public float standingReward = 0.001f;
    public float targetProgressReward = 0.1f;
    public float forwardReward = 0.01f;

    private float previousTargetDistance;

    [Header("Penalties")]
    public float fallPenalty = -2f;
    public float collisionPenalty = -0.5f;
    public float collisionPenaltyCooldown = 0.5f;

    [Header("Obstacle Detection")]
    public float obstacleRayDistance = 6f;
    public float obstacleRayHeight = 0f;
    public LayerMask obstacleLayers;
    public bool showObstacleRays = true;

    private const int ObstacleRayCount = 8;
    private float[] obstacleDistances = new float[ObstacleRayCount];

    [Header("Maze")]
    public Transform mazeCenter;
    public Vector2 mazeSize = new Vector2(50f, 50f);
    public MazeCheckpointManager checkpointManager;

    [Header("Heuristic Controller")]
    public bool useHeuristic = true;

    [Range(0.1f, 5f)]
    public float gaitFrequency = 1.5f;

    [Range(0f, 1f)]
    public float gaitAmplitude = 0.5f;

    [Range(0f, 1f)]
    public float steeringStrength = 0.7f;

    [Range(0f, 1f)]
    public float obstacleAvoidanceStrength = 0.8f;

    [Range(0f, 1f)]
    public float minimumGaitAmplitude = 0.15f;

    private float gaitPhase;

    [Header("Debug Overlay")]
    public bool showDebugOverlay = true;

    private float currentUpright;
    private float calculatedStandingHeight;
    private float groundHeight;

    private int episodeCount = 0;
    private int totalSteps = 0;

    private string agentState = "Initializing";
    private string lastEvent = "None";

    private Rigidbody[] allRigidbodies;

    private Vector3[] initialLocalPositions;
    private Quaternion[] initialLocalRotations;

    private Vector3 initialRootPosition;
    private Quaternion initialRootRotation;

    private bool initialPoseSaved = false;

    private float episodeStartHeight;

    private Vector3 startPosition;
    private Quaternion startRotation;

    private Quaternion[] startUpperRotations;
    private Quaternion[] startLowerRotations;

    private Vector3 previousPosition;

    private GUIStyle overlayStyle;
    private GUIStyle titleStyle;

    private float lastCollisionPenaltyTime = -999f;

    private void OnCollisionEnter(Collision collision)
    {
        int layerMask = 1 << collision.gameObject.layer;

        if ((obstacleLayers.value & layerMask) == 0)
            return;

        if (Time.time - lastCollisionPenaltyTime >= collisionPenaltyCooldown)
        {
            lastCollisionPenaltyTime = Time.time;
            AddReward(collisionPenalty);
            lastEvent = "Wall collision";
        }
    }
    private void DetectObstacles()
    {
        Vector3 origin = crawlerRigidbody.position
            + WorldUp * obstacleRayHeight;

        // Rzutujemy kierunek przodu robota na p³aszczyznê poziom¹.
        Vector3 forward = Vector3.ProjectOnPlane(
            BodyForward, WorldUp
        ).normalized;

        // Wyznaczamy kierunek boczny.
        Vector3 right = Vector3.Cross(WorldUp, forward).normalized;

        Vector3[] directions =
        {
        forward,
        (forward + right).normalized,
        right,
        (-forward + right).normalized,
        -forward,
        (-forward - right).normalized,
        -right,
        (forward - right).normalized
    };

        for (int i = 0; i < ObstacleRayCount; i++)
        {
            if (Physics.Raycast(
                origin,
                directions[i],
                out RaycastHit hit,
                obstacleRayDistance,
                obstacleLayers,
                QueryTriggerInteraction.Ignore))
            {
                // 0 = œciana bardzo blisko, 1 = œciana daleko.
                obstacleDistances[i] =
                    Mathf.Clamp01(hit.distance / obstacleRayDistance);

                if (showObstacleRays)
                {
                    Debug.DrawLine(origin, hit.point, Color.red);
                }
            }
            else
            {
                // Brak przeszkody w zasiêgu promienia.
                obstacleDistances[i] = 1f;

                if (showObstacleRays)
                {
                    Debug.DrawRay(
                        origin,
                        directions[i] * obstacleRayDistance,
                        Color.green
                    );
                }
            }
        }
    }

    private Vector3 GetRandomTargetPosition()
    {
        if (mazeCenter == null)
        {
            Debug.LogError("Maze Center is not assigned in CrawlerAgent.");
            return target != null ? target.position : crawlerRigidbody.position;
        }

        for (int i = 0; i < maxSpawnAttempts; i++)
        {
            float x = Random.Range(-mazeSize.x / 2f, mazeSize.x / 2f);
            float z = Random.Range(-mazeSize.y / 2f, mazeSize.y / 2f);

            Vector3 candidate = mazeCenter.position +
                mazeCenter.right * x +
                mazeCenter.forward * z;

            candidate.y = mazeCenter.position.y + targetSpawnHeight;

            bool blocked = Physics.CheckSphere(
                candidate,
                targetClearanceRadius,
                obstacleLayers,
                QueryTriggerInteraction.Ignore
            );

            if (!blocked)
            {
                if (checkpointManager != null)
                {
                    float pathDistance =
                        checkpointManager.GetMazeDistance(
                            crawlerRigidbody.position,
                            candidate
                        );

                    if (float.IsInfinity(pathDistance))
                        continue;
                }

                return candidate;
            }
        }

        Debug.LogWarning("Nie znaleziono wolnego miejsca dla targetu. Pozostawiam poprzedni¹ pozycjê.");
        return target != null ? target.position : mazeCenter.position;
    }

    // =========================================
    // ROBOT COORDINATE SYSTEM
    // =========================================

    // World Y is the gravity-up direction.
    private Vector3 WorldUp => Vector3.up;

    // Local +Z of the body is robot-up.
    private Vector3 BodyUp =>
        crawlerRigidbody.transform.forward;

    // Local -X of the body is robot-forward.
    private Vector3 BodyForward =>
        -crawlerRigidbody.transform.right;

    private float GetTargetPathDistance()
    {
        if (target == null)
            return float.PositiveInfinity;

        if (checkpointManager != null)
        {
            return checkpointManager.GetMazeDistance(
                crawlerRigidbody.position,
                target.position
            );
        }

        // Awaryjnie zwyk³a odleg³oœæ, jeœli manager nie jest przypisany.
        return Vector3.ProjectOnPlane(
            target.position - crawlerRigidbody.position,
            Vector3.up
        ).magnitude;
    }

    // =========================================
    // JOINT CONFIGURATION
    // =========================================

    private void ConfigureJoint(ConfigurableJoint joint)
    {
        joint.rotationDriveMode = RotationDriveMode.XYAndZ;

        JointDrive xDrive = joint.angularXDrive;
        xDrive.positionSpring = 400f;
        xDrive.positionDamper = 50f;
        xDrive.maximumForce = 1000f;
        joint.angularXDrive = xDrive;

        JointDrive yzDrive = joint.angularYZDrive;
        yzDrive.positionSpring = 400f;
        yzDrive.positionDamper = 50f;
        yzDrive.maximumForce = 1000f;
        joint.angularYZDrive = yzDrive;
    }

    // =========================================
    // INITIALIZATION
    // =========================================

    public override void Initialize()
    {
        MaxStep = maxEpisodeSteps;

        if (crawlerRigidbody == null)
        {
            Debug.LogError("Crawler Rigidbody is not assigned!");
            return;
        }

        initialRootPosition = crawlerRigidbody.position;
        initialRootRotation = crawlerRigidbody.rotation;

        startPosition = initialRootPosition;
        startRotation = initialRootRotation;

        feetOnGround = new bool[FeetTrigger.Length];

        startUpperRotations = new Quaternion[UpperJoint.Length];
        startLowerRotations = new Quaternion[LowerJoint.Length];

        foreach (ConfigurableJoint joint in UpperJoint)
            ConfigureJoint(joint);

        foreach (ConfigurableJoint joint in LowerJoint)
            ConfigureJoint(joint);

        for (int i = 0; i < UpperJoint.Length; i++)
            startUpperRotations[i] = UpperJoint[i].transform.rotation;

        for (int i = 0; i < LowerJoint.Length; i++)
            startLowerRotations[i] = LowerJoint[i].transform.rotation;

        // Save all robot rigidbodies.
        allRigidbodies = GetComponentsInChildren<Rigidbody>();

        initialLocalPositions = new Vector3[allRigidbodies.Length];
        initialLocalRotations = new Quaternion[allRigidbodies.Length];

        for (int i = 0; i < allRigidbodies.Length; i++)
        {
            initialLocalPositions[i] =
                Quaternion.Inverse(initialRootRotation) *
                (allRigidbodies[i].position - initialRootPosition);

            initialLocalRotations[i] =
                Quaternion.Inverse(initialRootRotation) *
                allRigidbodies[i].rotation;
        }

        CalculateStandingHeight();

        initialPoseSaved = true;

        previousPosition = crawlerRigidbody.position;

        Debug.Log(
            "Crawler initialized. Rigidbody count: " +
            allRigidbodies.Length
        );

        Debug.Log(
            "Body Up: " + BodyUp +
            " | Body Forward: " + BodyForward +
            " | World Up: " + WorldUp
        );
    }

    // =========================================
    // STANDING HEIGHT
    // =========================================

    private void CalculateStandingHeight()
    {
        Collider bodyCollider =
            crawlerRigidbody.GetComponent<Collider>();

        if (bodyCollider == null)
        {
            Debug.LogError("Crawler Rigidbody has no Collider!");
            return;
        }

        // Assumes the robot is initially aligned so local +Z
        // corresponds to world +Y.
        float bodyHeight = bodyCollider.bounds.size.y;

        calculatedStandingHeight =
            bodyHeight * standingHeightMultiplier;

        // Estimate ground height from the lowest foot trigger.
        float lowestFootY = float.PositiveInfinity;

        foreach (Collider foot in FeetTrigger)
        {
            if (foot == null)
                continue;

            if (foot.bounds.min.y < lowestFootY)
                lowestFootY = foot.bounds.min.y;
        }

        if (float.IsPositiveInfinity(lowestFootY))
        {
            groundHeight = bodyCollider.bounds.min.y;
            Debug.LogWarning(
                "Feet colliders not found. Using body collider for ground estimate."
            );
        }
        else
        {
            groundHeight = lowestFootY;
        }

        Debug.Log(
            "Body height: " + bodyHeight +
            " | Standing threshold: " + calculatedStandingHeight +
            " | Ground Y: " + groundHeight
        );
    }

    // =========================================
    // RESET ROBOT
    // =========================================

    private void ResetRobot(Vector3 spawnPosition)
    {
        if (!initialPoseSaved)
            return;

        foreach (Rigidbody rb in allRigidbodies)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }

        crawlerRigidbody.position = spawnPosition;
        crawlerRigidbody.rotation = initialRootRotation;

        for (int i = 0; i < allRigidbodies.Length; i++)
        {
            Rigidbody rb = allRigidbodies[i];

            if (rb == crawlerRigidbody)
                continue;

            rb.position =
                spawnPosition +
                initialRootRotation * initialLocalPositions[i];

            rb.rotation =
                initialRootRotation * initialLocalRotations[i];

            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }

        // Restore initial joint targets.
        foreach (ConfigurableJoint joint in UpperJoint)
            joint.targetRotation = Quaternion.identity;

        foreach (ConfigurableJoint joint in LowerJoint)
            joint.targetRotation = Quaternion.identity;

        Physics.SyncTransforms();

        foreach (Rigidbody rb in allRigidbodies)
            rb.WakeUp();
    }

    // =========================================
    // FEET DETECTION
    // =========================================

    public void FootEnter(int footIndex)
    {
        if (footIndex >= 0 && footIndex < feetOnGround.Length)
            feetOnGround[footIndex] = true;
    }

    public void FootExit(int footIndex)
    {
        if (footIndex >= 0 && footIndex < feetOnGround.Length)
            feetOnGround[footIndex] = false;
    }

    private int GetTouchingFeetCount()
    {
        int count = 0;

        for (int i = 0; i < feetOnGround.Length; i++)
        {
            if (feetOnGround[i])
                count++;
        }

        return count;
    }

    // =========================================
    // EPISODE RESET
    // =========================================

    public override void OnEpisodeBegin()
    {
        currentEnergy = maxEnergy;
        episodeCount++;

        agentState = "Running";
        lastEvent = "Episode started";

        Vector3 spawnPosition = startPosition;
        ResetRobot(spawnPosition);

        previousUprightDot = Vector3.Dot(BodyUp, WorldUp);

        if (target != null)
        {
            target.position = GetRandomTargetPosition();
        }

        previousTargetDistance = GetTargetPathDistance();

        for (int i = 0; i < feetOnGround.Length; i++)
            feetOnGround[i] = false;

        previousPosition = crawlerRigidbody.position;

        currentUpright = 0f;

        if (checkpointManager != null)
        {
            checkpointManager.ResetCheckpoints();
        }
        else
        {
            Debug.LogError(
                "CrawlerAgent: CheckpointManager nie jest przypisany!"
            );
        }
    }

    // =========================================
    // OBSERVATIONS
    // =========================================

    public override void CollectObservations(VectorSensor sensor)
    {
        // Body linear velocity in agent-local coordinates.
        sensor.AddObservation(
            transform.InverseTransformDirection(
                crawlerRigidbody.linearVelocity
            )
        );

        // Body angular velocity in agent-local coordinates.
        sensor.AddObservation(
            transform.InverseTransformDirection(
                crawlerRigidbody.angularVelocity
            )
        );

        // Robot orientation.
        sensor.AddObservation(BodyUp);

        // Target direction.
        if (target != null)
        {
            Vector3 localTarget =
                crawlerRigidbody.transform.InverseTransformPoint(
                    target.position
                );

            sensor.AddObservation(localTarget);
            sensor.AddObservation(localTarget.magnitude);
            sensor.AddObservation(GetTargetPathDistance());
            //Debug.Log("Target local position: " + localTarget + " | Distance: " + localTarget.magnitude + " | Path Distance: " + GetTargetPathDistance());
        }
        else
        {
            sensor.AddObservation(Vector3.zero);
            sensor.AddObservation(0f);
            sensor.AddObservation(0f);
        }

        // Upper joints – X and Z rotation.
        foreach (ConfigurableJoint joint in UpperJoint)
        {
            Vector3 angles = joint.transform.localEulerAngles;

            sensor.AddObservation(Mathf.DeltaAngle(0f, angles.x) / 180f);
            sensor.AddObservation(Mathf.DeltaAngle(0f, angles.z) / 180f);
        }

        // Lower joints – X rotation only.
        foreach (ConfigurableJoint joint in LowerJoint)
        {
            Vector3 angles = joint.transform.localEulerAngles;
            sensor.AddObservation(Mathf.DeltaAngle(0f, angles.x) / 180f);
        }

        // Foot contacts.
        for (int i = 0; i < feetOnGround.Length; i++)
        {
            sensor.AddObservation(
                feetOnGround[i] ? 1f : 0f
            );
        }

        // Aktualizujemy pomiary i przekazujemy je do sieci PPO.
        DetectObstacles();

        for (int i = 0; i < ObstacleRayCount; i++)
        {
            sensor.AddObservation(obstacleDistances[i]);
        }
        sensor.AddObservation(
            maxEnergy > 0f ? currentEnergy / maxEnergy : 0f
        );
    }

    // =========================================
    // ACTIONS
    // =========================================

    public override void OnActionReceived(ActionBuffers actions)
    {
        totalSteps++;

        var continuousActions = actions.ContinuousActions;
        int index = 0;

        // Upper joints: X and Z.
        foreach (ConfigurableJoint joint in UpperJoint)
        {
            float actionX = continuousActions[index++];
            float actionZ = continuousActions[index++];

            float angleX = MapToRange(
                actionX,
                joint.lowAngularXLimit.limit,
                joint.highAngularXLimit.limit
            );

            float angleZ = MapToRange(
                actionZ,
                -joint.angularZLimit.limit,
                joint.angularZLimit.limit
            );

            joint.targetRotation = Quaternion.Euler(
                angleX,
                0f,
                angleZ
            );
        }
        
        // Drain energy over time.
        currentEnergy -= energyDrainPerSecond * Time.deltaTime;
        if (currentEnergy <= 0f)
        {
            currentEnergy = 0f;
            AddReward(energyDepletedPenalty);
            EndEpisode();
            return;
        }

        // Lower joints: X.
        foreach (ConfigurableJoint joint in LowerJoint)
        {
            float actionX = continuousActions[index++];

            float angleX = MapToRange(
                actionX,
                joint.lowAngularXLimit.limit,
                joint.highAngularXLimit.limit
            );

            joint.targetRotation = Quaternion.Euler(
                angleX,
                0f,
                0f
            );
        }

        CalculateReward();
    }

    // =========================================
    // ACTION MAPPING
    // =========================================

    private float MapToRange(float action, float min, float max)
    {
        action = Mathf.Clamp(action, -1f, 1f);

        return Mathf.Lerp(
            min,
            max,
            (action + 1f) * 0.5f
        );
    }

    // =========================================
    // REWARD SYSTEM - STANDING, NAVIGATION AND OBSTACLE AVOIDANCE
    // =========================================

    [Header("Fall Detection")]
    [Range(0f, 1f)]
    public float fallAngleThreshold = -0.5f;

    private float previousUprightDot;
    private float previousBodyHeight;

    private void CalculateReward()
    {
        float uprightDot = Vector3.Dot(BodyUp, WorldUp);
        float bodyHeight = crawlerRigidbody.position.y - groundHeight;

        Vector3 horizontalVelocity = Vector3.ProjectOnPlane(
            crawlerRigidbody.linearVelocity,
            WorldUp
        );

        Vector3 forwardFlat = Vector3.ProjectOnPlane(
            BodyForward,
            WorldUp
        );

        float forwardSpeed = 0f;

        if (forwardFlat.sqrMagnitude > 0.0001f)
        {
            forwardFlat.Normalize();

            forwardSpeed = Vector3.Dot(
                horizontalVelocity,
                forwardFlat
            );

            // Nagroda za rzeczywisty ruch do przodu.
            float movementReward = Mathf.Max(0f, forwardSpeed)
                * forwardReward
                * Time.fixedDeltaTime;

            AddReward(movementReward);

            // Wizualizacja kierunku ruchu.
            Debug.DrawRay(
                crawlerRigidbody.position,
                forwardFlat * 2f,
                Color.cyan
            );

            Debug.DrawRay(
                crawlerRigidbody.position,
                horizontalVelocity,
                Color.green
            );
        }

        if (uprightDot < fallAngleThreshold)
        {
            AddReward(fallPenalty);

            agentState = "FALLEN";
            lastEvent = "Excessive tilt";

            EndEpisode();
            return;
        }

        // Postêp w labiryncie obliczany przez BFS.
        float currentDistance = GetTargetPathDistance();

        if (!float.IsInfinity(currentDistance) &&
            !float.IsNaN(currentDistance))
        {
            float distanceChange =
                previousTargetDistance - currentDistance;

            AddReward(distanceChange * targetProgressReward);

            previousTargetDistance = currentDistance;
        }

        bool upright = uprightDot >= uprightDotThreshold;
        bool bodyRaised = bodyHeight >= calculatedStandingHeight - standingTolerance;

        if (upright && bodyRaised)
        {
            AddReward(standingReward);
            agentState = "Standing";
        }
        else
        {
            agentState = "Trying to stand";
        }

        previousUprightDot = uprightDot;
        currentUpright = bodyHeight;
    }

    // =========================================
    // TARGET COLLECTION
    // =========================================
    public void CollectTarget()
    {
        AddReward(collectionReward);
        currentEnergy = maxEnergy;

        agentState = "Target collected";
        lastEvent = "Target collected! Energy restored.";

        if (checkpointManager != null)
            checkpointManager.ResetCheckpoints();

        if (target != null)
        {
            target.position = GetRandomTargetPosition();

            previousTargetDistance = GetTargetPathDistance();
        }
    }

    // =========================================
    // DEBUG OVERLAY
    // =========================================
    private Vector2 debugScrollPosition;
    private void OnGUI()
    {
        if (!showDebugOverlay || crawlerRigidbody == null)
            return;

        // Inicjalizacja stylów GUI.
        if (overlayStyle == null)
        {
            overlayStyle = new GUIStyle(GUI.skin.label);
            overlayStyle.fontSize = 13;
            overlayStyle.normal.textColor = Color.white;
            overlayStyle.wordWrap = true;

            titleStyle = new GUIStyle(GUI.skin.label);
            titleStyle.fontSize = 17;
            titleStyle.fontStyle = FontStyle.Bold;
            titleStyle.normal.textColor = Color.cyan;
        }

        // Odleg³oœæ od celu.
        float distance = target != null
            ? Vector3.Distance(crawlerRigidbody.position, target.position)
            : -1f;

        // K¹t przechylenia wzglêdem pionu.
        float uprightDot = Vector3.Dot(BodyUp, WorldUp);
        float tiltAngle = Vector3.Angle(BodyUp, WorldUp);

        // Próg upadku.
        float fallAngle = Mathf.Acos(
            Mathf.Clamp(fallAngleThreshold, -1f, 1f)
        ) * Mathf.Rad2Deg;

        int touchingFeet = GetTouchingFeetCount();

        float reward = GetCumulativeReward();

        // Kolor zale¿ny od przechylenia.
        Color tiltColor;

        if (uprightDot <= 0f)
            tiltColor = Color.red;
        else if (tiltAngle > 60f)
            tiltColor = new Color(1f, 0.5f, 0f);
        else
            tiltColor = Color.green;

        // Dopasowanie panelu do rozmiaru ekranu.
        float panelWidth = Mathf.Min(220f, Screen.width - 30f);
        float panelHeight = Screen.height - 30f;

        GUILayout.BeginArea(
            new Rect(15, 15, panelWidth, panelHeight)
        );

        GUI.Box(
            new Rect(0, 0, panelWidth, panelHeight),
            ""
        );

        // Przewijanie zawartoœci panelu.
        debugScrollPosition = GUILayout.BeginScrollView(
            debugScrollPosition,
            GUILayout.Width(panelWidth),
            GUILayout.Height(panelHeight)
        );

        GUILayout.BeginVertical();

        GUILayout.Space(5);

        GUILayout.Label("CRAWLER AGENT", titleStyle);

        GUILayout.Space(8);

        GUILayout.Label("Episode: " + episodeCount, overlayStyle);

        GUILayout.Label(
            "Step: " + StepCount + " / " + MaxStep,
            overlayStyle
        );

        GUILayout.Label("State: " + agentState, overlayStyle);

        GUILayout.Space(5);
        GUILayout.Label("=== ENERGY ===", titleStyle);

        float energyPercent = maxEnergy > 0f
            ? Mathf.Clamp01(currentEnergy / maxEnergy)
            : 0f;

        GUILayout.Label(
            "Energy: " + currentEnergy.ToString("F1") +
            " / " + maxEnergy.ToString("F1") +
            " (" + (energyPercent * 100f).ToString("F0") + "%)",
            overlayStyle
        );

        // Kolor paska energii.
        Color energyColor;

        if (energyPercent > 0.6f)
            energyColor = Color.green;
        else if (energyPercent > 0.3f)
            energyColor = Color.yellow;
        else
            energyColor = Color.red;

        // Rysowanie paska.
        Rect energyBar = GUILayoutUtility.GetRect(180, 18);

        GUI.Box(energyBar, "");

        Rect energyFill = new Rect(
            energyBar.x + 2,
            energyBar.y + 2,
            (energyBar.width - 4) * energyPercent,
            energyBar.height - 4
        );

        GUI.color = energyColor;
        GUI.DrawTexture(energyFill, Texture2D.whiteTexture);
        GUI.color = Color.white;

        GUILayout.Space(8);

        GUILayout.Space(5);

        GUILayout.Label("=== BODY TILT ===", titleStyle);

        GUI.color = tiltColor;

        GUILayout.Label(
            "Tilt angle: " + tiltAngle.ToString("F1") + " degrees",
            overlayStyle
        );

        GUILayout.Label(
            "Upright Dot: " + uprightDot.ToString("F3"),
            overlayStyle
        );

        GUILayout.Label(
            "Fall threshold: " + fallAngle.ToString("F1") + " degrees",
            overlayStyle
        );

        GUILayout.Label(
            uprightDot <= 0f
                ? "DANGER: EPISODE WILL END"
                : "Tilt status: Recoverable",
            overlayStyle
        );

        GUI.color = Color.white;

        // Pasek przechylenia 0-180 stopni.
        Rect barRect = GUILayoutUtility.GetRect(180, 22);
        GUI.Box(barRect, "");

        float normalizedTilt = Mathf.Clamp01(tiltAngle / 180f);

        Rect fillRect = new Rect(
            barRect.x + 2,
            barRect.y + 2,
            (barRect.width - 4) * normalizedTilt,
            barRect.height - 4
        );

        GUI.color = tiltColor;
        GUI.DrawTexture(fillRect, Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUILayout.Space(8);
        GUILayout.Label("=== STANDING ===", titleStyle);
        GUILayout.Label(
            "Body height: " + currentUpright.ToString("F2"),
            overlayStyle
        );
        GUILayout.Label(
            "Standing threshold: " +
            calculatedStandingHeight.ToString("F2"),
            overlayStyle
        );
        GUILayout.Label(
            "Feet touching ground: " +
            touchingFeet + " / " + feetOnGround.Length,
            overlayStyle
        );
        GUILayout.Space(8);
        GUILayout.Label("=== TRAINING ===", titleStyle);
        GUILayout.Label(
            "Distance to target: " +
            (distance >= 0 ? distance.ToString("F2") : "No target"),
            overlayStyle
        );
        GUILayout.Label(
            "Episode reward: " + reward.ToString("F3"),
            overlayStyle
        );
        GUILayout.Label("Last event: " + lastEvent, overlayStyle);
        GUILayout.EndVertical();
        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }

    public override void Heuristic(in ActionBuffers actionsOut)
    {
        var actions = actionsOut.ContinuousActions;

        int index = 0;

        // =====================================
        // 1. KIERUNEK DO CELU
        // =====================================

        Vector3 targetDirection = Vector3.zero;

        if (target != null)
        {
            targetDirection = Vector3.ProjectOnPlane(
                target.position - crawlerRigidbody.position,
                WorldUp
            ).normalized;
        }

        Vector3 forward = Vector3.ProjectOnPlane(
            BodyForward,
            WorldUp
        ).normalized;

        Vector3 right = Vector3.Cross(
            WorldUp,
            forward
        ).normalized;

        float targetSteering = Vector3.Dot(
            targetDirection,
            right
        );

        // =====================================
        // 2. UNIKANIE PRZESZKÓD
        // =====================================

        DetectObstacles();

        float leftObstacle =
            (obstacleDistances[6] +
             obstacleDistances[7]) * 0.5f;

        float rightObstacle =
            (obstacleDistances[2] +
             obstacleDistances[3]) * 0.5f;

        // Mniejsza wartoœæ oznacza bli¿sz¹ przeszkodê.
        float obstacleSteering =
            rightObstacle - leftObstacle;

        // =====================================
        // 3. £¥CZENIE KIERUNKÓW
        // =====================================

        float steering = Mathf.Clamp(
            targetSteering * steeringStrength +
            obstacleSteering * obstacleAvoidanceStrength,
            -1f,
            1f
        );

        // =====================================
        // 4. REGULACJA AMPLITUDY CHODU
        // =====================================

        float frontObstacle = obstacleDistances[0];

        float movementAmplitude = Mathf.Lerp(
            minimumGaitAmplitude,
            gaitAmplitude,
            frontObstacle
        );

        // =====================================
        // 5. GENEROWANIE FAZY CHODU
        // =====================================

        gaitPhase += Time.fixedDeltaTime *
                     gaitFrequency *
                     Mathf.PI * 2f;

        // =====================================
        // 6. STEROWANIE GÓRNYMI STAWAMI
        // =====================================

        for (int i = 0; i < UpperJoint.Length; i++)
        {
            // Zak³adana kolejnoœæ:
            // 0 - przednia lewa
            // 1 - przednia prawa
            // 2 - tylna lewa
            // 3 - tylna prawa

            float phaseOffset = (i == 0 || i == 3)
                ? 0f
                : Mathf.PI;

            float phase = gaitPhase + phaseOffset;

            float swing = Mathf.Sin(phase);

            float actionX = swing * movementAmplitude;

            // Korekta kierunku skrêtu.
            float actionZ = steering * 0.5f;

            // Przy skrêcie ograniczamy ruch koñczyn.
            actionX *= 1f - Mathf.Abs(steering) * 0.3f;

            actions[index++] = Mathf.Clamp(
                actionX,
                -1f,
                1f
            );

            actions[index++] = Mathf.Clamp(
                actionZ,
                -1f,
                1f
            );
        }

        // =====================================
        // 7. STEROWANIE DOLNYMI STAWAMI
        // =====================================

        for (int i = 0; i < LowerJoint.Length; i++)
        {
            float phaseOffset = (i == 0 || i == 3)
                ? 0f
                : Mathf.PI;

            float phase = gaitPhase + phaseOffset;

            float kneeMovement = Mathf.Max(
                0f,
                Mathf.Sin(phase)
            );

            float actionX = -kneeMovement *
                            movementAmplitude;

            actions[index++] = Mathf.Clamp(
                actionX,
                -1f,
                1f
            );
        }
    }
}