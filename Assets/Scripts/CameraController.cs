using System.Collections;
using UnityEngine;

/// <summary>
/// Dynamic 3D camera choreography (dev-main seq: 617):
///  - Ready/Title: orbits in front of Kiki showing her face (gentle sway).
///  - On Start: smoothly orbits ~180° around Kiki to the chase camera behind her back.
///  - Running: stride/handheld bob, dynamic FOV widening with speed, lagged horizontal follow,
///             counter-roll opposite the lane change direction, curved-track following.
///  - Collision: positional + rotational shake impulse.
///  - GameOver: orbits back to the front of Kiki to show her face (@pain pose).
/// </summary>
public class CameraController : MonoBehaviour
{
    [Header("Title / GameOver (front of Kiki)")]
    [SerializeField] private float titleAngle = 28f;
    [SerializeField] private float titleDistance = 5.4f;
    [SerializeField] private float titleHeight = 1.55f;
    [SerializeField] private float titleFov = 42f;
    [SerializeField] private float gameOverDistance = 4.9f;
    [SerializeField] private float gameOverHeight = 1.5f;
    [SerializeField] private float gameOverFov = 41f;

    [Header("Chase (behind Kiki)")]
    [SerializeField] private float chaseDistance = 10.5f;
    [SerializeField] private float chaseHeight = 3.5f;
    [SerializeField] private float chaseFov = 50f;
    [SerializeField] private float maxFovBoost = 12f;
    [SerializeField] private float orbitDuration = 1.7f;
    [SerializeField] private float followXFactor = 0.42f;
    [SerializeField] private float followLag = 0.16f;
    [SerializeField] private float laneRollDegrees = 6.5f;
    [SerializeField] private float bobAmplitude = 0.038f;
    [SerializeField] private float swayAmplitude = 0.022f;

    [Header("Look")]
    [SerializeField] private float frontLookHeight = 1.25f;
    [SerializeField] private float chaseLookHeight = 1.84f;
    [SerializeField] private float chaseLookXFactor = 0.62f;

    [Header("Shake")]
    [SerializeField] private float shakeDuration = 0.34f;
    [SerializeField] private float shakeMagnitude = 0.42f;

    [SerializeField] private Transform target;
    private Camera cam;
    private PlayerController player;

    private float orbitT;          // 0 = front (title / game over), 1 = chase behind
    private float fov;
    private float lagX;
    private float lagVelocity;
    private float roll;
    private float bobTime;
    private float titleClock;
    private Vector3 shakeOffset;
    private Coroutine shakeCoroutine;

    private void Awake()
    {
        cam = GetComponent<Camera>();
        if (cam != null)
        {
            cam.orthographic = false;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 280f;
            cam.allowHDR = false;
            cam.allowMSAA = true;
        }
        orbitT = 0f;
        fov = titleFov;
        if (target != null)
        {
            lagX = target.position.x * followXFactor;
        }
        ApplyRig(GameState.Ready, 0f, 0f, 0f, 0f, true);
    }

    private void LateUpdate()
    {
        GameManager gm = GameManager.Instance;
        GameState state = gm != null ? gm.CurrentState : GameState.Ready;
        if (player == null && gm != null)
        {
            player = gm.Player;
        }
        if (player == null && target != null)
        {
            player = target.GetComponent<PlayerController>();
        }

        float logicalX = player != null ? player.LogicalX : (target != null ? target.position.x : 0f);
        float laneVel = player != null ? player.LaneVelocityNormalized : 0f;
        float speedT = (gm != null && state == GameState.Playing)
            ? Mathf.Clamp01(Mathf.InverseLerp(13f, 24f, gm.WorldSpeed))
            : 0f;
        // Fever mode widens the FOV / quickens the stride for an extra sense of speed (seq 645 #9).
        if (gm != null && state == GameState.Playing && gm.FeverActive)
        {
            speedT = Mathf.Clamp01(speedT + 0.30f);
        }

        float unscaledDt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);

        if (state == GameState.Playing)
        {
            orbitT = Mathf.MoveTowards(orbitT, 1f, unscaledDt / Mathf.Max(0.05f, orbitDuration));
        }
        else if (state == GameState.GameOver || state == GameState.Ready)
        {
            orbitT = Mathf.MoveTowards(orbitT, 0f, unscaledDt / Mathf.Max(0.05f, orbitDuration));
        }
        // Paused: keep the current orbit position.

        titleClock += unscaledDt;
        if (state == GameState.Playing)
        {
            bobTime += unscaledDt * Mathf.Lerp(8f, 13f, speedT);
        }

        ApplyRig(state, logicalX, laneVel, speedT, unscaledDt, false);
    }

    /// <summary>
    /// Edit-mode screenshot helper: forces the rig to a state/orbit and snaps every smoothed value.
    /// </summary>
    public void EditorCapturePose(GameState state, float forcedOrbit, float logicalPlayerX, float speedT)
    {
        orbitT = Mathf.Clamp01(forcedOrbit);
        ApplyRig(state, logicalPlayerX, 0f, speedT, 0f, true);
    }

    private void ApplyRig(GameState state, float logicalPlayerX, float laneVelocityNorm, float speedT,
        float unscaledDt, bool snap)
    {
        if (cam == null)
        {
            cam = GetComponent<Camera>();
        }
        float eased = Mathf.SmoothStep(0f, 1f, orbitT);
        bool gameOver = state == GameState.GameOver;

        // Gentle front orbit drift on the title screen (and after returning to the front on game over).
        float frontAngle = titleAngle + Mathf.Sin(titleClock * 0.5f) * 7f * (1f - eased);
        float angleDeg = Mathf.Lerp(frontAngle, 180f, eased);
        float angleRad = angleDeg * Mathf.Deg2Rad;

        float frontDist = gameOver ? gameOverDistance : titleDistance;
        float frontHeight = gameOver ? gameOverHeight : titleHeight;
        float frontFov = gameOver ? gameOverFov : titleFov;

        // Orbit radius is tight near Kiki and expands to the chase distance once behind her.
        float radius = Mathf.Lerp(frontDist, chaseDistance, eased * eased);
        float orbitX = logicalPlayerX + Mathf.Sin(angleRad) * radius;
        float orbitZ = Mathf.Cos(angleRad) * radius;

        float lagTarget = logicalPlayerX * followXFactor;
        if (snap)
        {
            lagX = lagTarget;
            lagVelocity = 0f;
        }
        else
        {
            lagX = Mathf.SmoothDamp(lagX, lagTarget, ref lagVelocity, followLag, Mathf.Infinity, Mathf.Max(0.0001f, unscaledDt));
        }

        float camLogicalX = Mathf.Lerp(orbitX, lagX, eased);
        float camLogicalZ = orbitZ; // at eased=1 -> cos(180°)*chaseDistance = -chaseDistance
        float camHeight = Mathf.Lerp(frontHeight, chaseHeight, eased);

        // seq 640 #5: keep a base stride bob even at the start speed (speedT used to zero it out).
        float bobAmt = bobAmplitude * Mathf.Lerp(0.55f, 1f, speedT) * eased;
        float bob = Mathf.Sin(bobTime) * bobAmt;
        float sway = Mathf.Sin(bobTime * 0.5f) * swayAmplitude * Mathf.Lerp(0.6f, 1f, speedT) * eased;

        Vector3 camWorld = TrackCurve.ToWorld(camLogicalX + sway, camHeight + bob, camLogicalZ);

        float lookX = Mathf.Lerp(logicalPlayerX, logicalPlayerX * chaseLookXFactor, eased);
        float lookY = Mathf.Lerp(frontLookHeight, chaseLookHeight, eased);
        Vector3 lookWorld = TrackCurve.ToWorld(lookX, lookY, 0f);

        // Counter-roll opposite the lane-change lean + tiny handheld sway roll.
        float targetRoll = laneVelocityNorm * laneRollDegrees * eased
            + Mathf.Sin(bobTime * 0.5f) * 0.25f * speedT * eased;
        if (snap)
        {
            roll = targetRoll;
        }
        else
        {
            roll = Mathf.Lerp(roll, targetRoll, 1f - Mathf.Exp(-8f * Mathf.Max(0.0001f, unscaledDt)));
        }

        Vector3 shakePos = snap ? Vector3.zero : shakeOffset;
        Quaternion rotation = Quaternion.LookRotation(lookWorld - camWorld, Vector3.up);
        rotation *= Quaternion.Euler(0f, 0f, roll);
        if (!snap && (Mathf.Abs(shakeOffset.x) > 0.0001f || Mathf.Abs(shakeOffset.y) > 0.0001f))
        {
            rotation *= Quaternion.Euler(shakeOffset.y * 2.4f, 0f, shakeOffset.x * 2.4f);
        }

        float chaseFovNow = chaseFov + maxFovBoost * speedT;
        float targetFov = Mathf.Lerp(frontFov, chaseFovNow, eased);
        fov = snap ? targetFov : Mathf.Lerp(fov, targetFov, 1f - Mathf.Exp(-4.5f * Mathf.Max(0.0001f, unscaledDt)));

        transform.position = camWorld + shakePos;
        transform.rotation = rotation;
        if (cam != null)
        {
            cam.fieldOfView = fov;
        }
    }

    public void TriggerShake()
    {
        if (shakeCoroutine != null)
        {
            StopCoroutine(shakeCoroutine);
        }
        shakeCoroutine = StartCoroutine(ShakeRoutine());
    }

    private IEnumerator ShakeRoutine()
    {
        float elapsed = 0f;

        while (elapsed < shakeDuration)
        {
            float damper = 1f - (elapsed / Mathf.Max(0.001f, shakeDuration));
            shakeOffset = Random.insideUnitSphere * (shakeMagnitude * damper);
            shakeOffset.z = 0f;

            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        shakeOffset = Vector3.zero;
        shakeCoroutine = null;
    }
}
