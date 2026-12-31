using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Kiki (the rabbit) controller: 3-lane swipe/drag movement normalized by Screen.width,
/// smooth banking/tilt, invulnerability hearts, swept collision entry points and Animator states.
/// </summary>
public class PlayerController : MonoBehaviour
{
    [Header("Lanes")]
    [SerializeField] private int laneCount = 3;
    [SerializeField] private float laneWidth = 2.8f;
    [SerializeField] private float laneChangeSmooth = 0.11f;

    [Header("Input (normalized by Screen.width)")]
    [SerializeField] private float swipeThreshold = 0.075f;

    [Header("Visual")]
    [SerializeField] private Transform visualPivot;
    [SerializeField] private Animator kikiAnimator;
    [SerializeField] private float tiltAngle = 18f;
    [SerializeField] private float tiltSmooth = 12f;
    [SerializeField] private float hopHeight = 0.055f;
    [SerializeField] private float hopSpeed = 14f;

    [Header("Collision")]
    [SerializeField] private float playerHalfWidth = 0.38f;
    [SerializeField] private float playerHalfDepth = 0.35f;
    [SerializeField] private float invulnerableDuration = 1.4f;
    [SerializeField] private ParticleSystem crashEffect;
    [SerializeField] private ParticleSystem dustEffect;
    [SerializeField] private CameraController cameraController;

    private static readonly int StateIdle = Animator.StringToHash("Idle");
    private static readonly int StateRun = Animator.StringToHash("Run");
    private static readonly int StatePain = Animator.StringToHash("Pain");

    private readonly List<Renderer> kikiRenderers = new List<Renderer>();
    private int laneIndex;
    private float currentX;
    private float velocityX;
    private float tilt;
    private float invulnTimer;
    private float painTimer;
    private float hopTime;
    private bool pointerDown;
    private float dragAccum;
    private Vector2 lastMousePosition;
    private bool isDead;
    private bool renderersVisible = true;

    public bool IsDead => isDead;
    public float X => transform.position.x;
    public float Z => transform.position.z;
    /// <summary>Lane-space X (without the track curve offset).</summary>
    public float LogicalX => currentX;
    /// <summary>SmoothDamp lane velocity normalised to -1..1 (drives the camera counter-roll).</summary>
    public float LaneVelocityNormalized => Mathf.Clamp(velocityX / 22f, -1f, 1f);
    public float HalfWidth => playerHalfWidth;
    public float HalfDepth => playerHalfDepth;
    public bool IsInvulnerable => invulnTimer > 0f;

    private void Awake()
    {
        laneIndex = laneCount / 2;
        currentX = LaneX(laneIndex);
        ApplyWorldPosition();

        if (visualPivot == null)
        {
            visualPivot = transform;
        }

        kikiRenderers.Clear();
        kikiRenderers.AddRange(GetComponentsInChildren<Renderer>(true));

        PlayAnim(StateIdle);
    }

    private float LaneX(int index)
    {
        return (index - (laneCount - 1) * 0.5f) * laneWidth;
    }

    public void OnGameStarted()
    {
        isDead = false;
        invulnTimer = 0f;
        painTimer = 0f;
        hopTime = 0f;
        laneIndex = laneCount / 2;
        currentX = LaneX(laneIndex);
        velocityX = 0f;
        tilt = 0f;
        dragAccum = 0f;
        pointerDown = false;
        ApplyWorldPosition();
        SetRenderersVisible(true);
        PlayAnim(StateRun);
        if (dustEffect != null)
        {
            dustEffect.Clear();
            dustEffect.Play();
        }
    }

    private void ApplyWorldPosition()
    {
        // Logical lane X + shared 3D track curve offset (bend X + hill Y) at the player's z = 0.
        transform.position = new Vector3(
            currentX + TrackCurve.OffsetX(0f),
            TrackCurve.OffsetY(0f),
            0f);
    }

    private void UpdateDust(bool running, float speedT)
    {
        if (dustEffect == null)
        {
            return;
        }

        ParticleSystem.EmissionModule emission = dustEffect.emission;
        emission.rateOverTime = running ? Mathf.Lerp(10f, 24f, speedT) : 0f;

        if (running)
        {
            if (!dustEffect.isPlaying && !isDead)
            {
                dustEffect.Play();
            }
        }
        else if (dustEffect.isPlaying)
        {
            dustEffect.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }
    }

    private void Update()
    {
        if (GameManager.Instance == null || GameManager.Instance.CurrentState != GameState.Playing)
        {
            UpdateTilt(0f);
            UpdateHop(false);
            UpdateDust(false, 0f);
            return;
        }

        if (isDead)
        {
            UpdateTilt(0f);
            UpdateDust(false, 0f);
            return;
        }

        HandleInput();

        float targetX = LaneX(laneIndex);
        currentX = Mathf.SmoothDamp(currentX, targetX, ref velocityX, laneChangeSmooth);
        ApplyWorldPosition();

        UpdateTilt(velocityX);
        UpdateHop(true);
        UpdateInvulnerability();
        UpdatePainAnim();
        UpdateDust(true, GameManager.Instance.DifficultyT);
    }

    private void HandleInput()
    {
        if (Input.touchCount > 0)
        {
            Touch touch = Input.GetTouch(0);
            // Ignore touches that start in the top HUD band (pause button etc.).
            if (touch.phase == TouchPhase.Began)
            {
                if (touch.position.y > Screen.height * 0.80f)
                {
                    pointerDown = false;
                    return;
                }
                pointerDown = true;
                dragAccum = 0f;
            }
            else if (touch.phase == TouchPhase.Moved && pointerDown)
            {
                float normalizedDx = touch.deltaPosition.x / Mathf.Max(1f, (float)Screen.width);
                AccumulateDrag(normalizedDx);
            }
            else if (touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled)
            {
                pointerDown = false;
                dragAccum = 0f;
            }
        }
        else
        {
            // Mouse drag fallback for the Unity editor / desktop.
            if (Input.GetMouseButtonDown(0))
            {
                if (Input.mousePosition.y <= Screen.height * 0.80f)
                {
                    pointerDown = true;
                    dragAccum = 0f;
                    lastMousePosition = Input.mousePosition;
                }
            }
            else if (Input.GetMouseButton(0) && pointerDown)
            {
                Vector2 current = Input.mousePosition;
                float normalizedDx = (current.x - lastMousePosition.x) / Mathf.Max(1f, (float)Screen.width);
                lastMousePosition = current;
                AccumulateDrag(normalizedDx);
            }
            else if (Input.GetMouseButtonUp(0))
            {
                pointerDown = false;
                dragAccum = 0f;
            }
        }

        if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A))
        {
            ChangeLane(-1);
        }
        if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D))
        {
            ChangeLane(1);
        }
    }

    private void AccumulateDrag(float normalizedDx)
    {
        dragAccum += normalizedDx;
        if (dragAccum >= swipeThreshold)
        {
            ChangeLane(1);
            dragAccum = 0f;
        }
        else if (dragAccum <= -swipeThreshold)
        {
            ChangeLane(-1);
            dragAccum = 0f;
        }
    }

    public void ChangeLane(int direction)
    {
        int next = Mathf.Clamp(laneIndex + direction, 0, laneCount - 1);
        if (next != laneIndex)
        {
            laneIndex = next;
        }
    }

    private void UpdateTilt(float velocity)
    {
        if (visualPivot == null)
        {
            return;
        }

        // velocityX from SmoothDamp peaks around laneWidth / laneChangeSmooth (~25 m/s) -> clamp to +-1.
        float normalized = Mathf.Clamp(velocity / 22f, -1f, 1f);
        float desiredTilt = -normalized * tiltAngle;
        tilt = Mathf.Lerp(tilt, desiredTilt, 1f - Mathf.Exp(-tiltSmooth * Time.deltaTime));
        visualPivot.localRotation = Quaternion.Euler(0f, 0f, tilt);
    }

    private void UpdateHop(bool running)
    {
        if (visualPivot == null)
        {
            return;
        }

        if (running)
        {
            hopTime += Time.deltaTime * hopSpeed;
            float hop = Mathf.Abs(Mathf.Sin(hopTime)) * hopHeight;
            Vector3 local = visualPivot.localPosition;
            local.y = hop;
            visualPivot.localPosition = local;
        }
        else
        {
            hopTime = 0f;
            Vector3 local = visualPivot.localPosition;
            local.y = Mathf.Lerp(local.y, 0f, 12f * Time.deltaTime);
            visualPivot.localPosition = local;
        }
    }

    private void UpdateInvulnerability()
    {
        if (invulnTimer <= 0f)
        {
            return;
        }

        invulnTimer -= Time.deltaTime;
        if (invulnTimer <= 0f)
        {
            SetRenderersVisible(true);
            renderersVisible = true;
            return;
        }

        bool visible = Mathf.Repeat(invulnTimer, 0.16f) > 0.08f;
        SetRenderersVisible(visible);
    }

    private void UpdatePainAnim()
    {
        if (painTimer <= 0f)
        {
            return;
        }

        painTimer -= Time.deltaTime;
        if (painTimer <= 0f && !isDead)
        {
            PlayAnim(StateRun);
        }
    }

    private void SetRenderersVisible(bool visible)
    {
        if (renderersVisible == visible)
        {
            return;
        }
        renderersVisible = visible;
        for (int i = 0; i < kikiRenderers.Count; i++)
        {
            if (kikiRenderers[i] != null)
            {
                kikiRenderers[i].enabled = visible;
            }
        }
    }

    private void PlayAnim(int stateHash)
    {
        if (kikiAnimator != null && kikiAnimator.runtimeAnimatorController != null)
        {
            kikiAnimator.Play(stateHash, 0, 0f);
        }
    }

    /// <summary>
    /// Called by ObstacleMover after its swept z-interval overlaps the player's z-span.
    /// Returns true when the hit was accepted (not invulnerable / not dead).
    /// </summary>
    public bool TryHitObstacle(float obstacleX, float obstacleHalfWidth, float obstacleZ, float obstacleHalfDepth)
    {
        if (isDead || GameManager.Instance == null || GameManager.Instance.CurrentState != GameState.Playing)
        {
            return false;
        }
        if (invulnTimer > 0f)
        {
            return false;
        }
        if (Mathf.Abs(X - obstacleX) > HalfWidth + obstacleHalfWidth)
        {
            return false;
        }
        if (Mathf.Abs(Z - obstacleZ) > HalfDepth + obstacleHalfDepth)
        {
            return false;
        }

        TakeHit();
        return true;
    }

    private void TakeHit()
    {
        bool aliveAfterHit = GameManager.Instance != null && GameManager.Instance.LoseHeart();

        // Collision vibration (review requirement).
        VibrationHelper.Collision();

        if (crashEffect != null)
        {
            crashEffect.transform.position = transform.position + new Vector3(0f, 0.75f, 0f);
            crashEffect.Clear();
            crashEffect.Play();
        }

        if (cameraController != null)
        {
            cameraController.TriggerShake();
        }

        if (aliveAfterHit)
        {
            invulnTimer = invulnerableDuration;
            painTimer = 0.45f;
            SetRenderersVisible(true);
            renderersVisible = true;
            PlayAnim(StatePain);
        }
        else
        {
            isDead = true;
            invulnTimer = 0f;
            SetRenderersVisible(true);
            renderersVisible = true;
            UpdateDust(false, 0f);
            PlayAnim(StatePain);
            if (GameManager.Instance != null)
            {
                GameManager.Instance.GameOver();
            }
        }
    }
}
