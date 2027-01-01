using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Kiki (the rabbit) controller: 3-lane swipe/drag movement normalized by Screen.width,
/// smooth banking/tilt, jump (up-swipe or tap, selectable in settings), invulnerability hearts,
/// swept collision entry points (logical lane X, obstacle height aware) and Animator states.
/// </summary>
public class PlayerController : MonoBehaviour
{
    [Header("Lanes")]
    [SerializeField] private int laneCount = 3;
    [SerializeField] private float laneWidth = 2.8f;
    [SerializeField] private float laneChangeSmooth = 0.11f;

    [Header("Input (normalized by Screen size)")]
    [SerializeField] private float swipeThreshold = 0.075f;
    [SerializeField] private float swipeUpThreshold = 0.055f;

    [Header("Jump")]
    [SerializeField] private float jumpVelocity = 10.6f;
    [SerializeField] private float jumpGravity = 30f;
    [SerializeField] private float jumpCooldown = 0.18f;

    [Header("Visual")]
    [SerializeField] private Transform visualPivot;
    [SerializeField] private Animator kikiAnimator;
    [SerializeField] private float tiltAngle = 18f;
    [SerializeField] private float tiltSmooth = 12f;
    [SerializeField] private float hopHeight = 0.055f;
    [SerializeField] private float hopSpeed = 14f;

    [Header("Characters (v1.1.3 — 10 Plumberry characters)")]
    [SerializeField] private GameObject[] characterModels = new GameObject[0];
    [SerializeField] private Animator[] characterAnimators = new Animator[0];

    [Header("Collision")]
    [SerializeField] private float playerHalfWidth = 0.38f;
    [SerializeField] private float playerHalfDepth = 0.35f;
    [SerializeField] private float invulnerableDuration = 1.4f;
    [SerializeField] private ParticleSystem crashEffect;
    [SerializeField] private ParticleSystem dustEffect;
    [SerializeField] private CameraController cameraController;
    [SerializeField] private SoundFx soundFx;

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
    private float dragAccumY;
    private Vector2 pointerStartPos;
    private float pointerDownTime;
    private bool pointerMoved;
    private Vector2 lastMousePosition;
    private bool isDead;
    private bool renderersVisible = true;

    // Jump state (logical height above the road).
    private float currentY;
    private float verticalVelocity;
    private bool grounded = true;
    private float jumpCooldownTimer;
    private int currentStateHash = StateIdle;

    public bool IsDead => isDead;
    public float X => transform.position.x;
    public float Z => transform.position.z;
    /// <summary>Lane-space X (without the track curve offset).</summary>
    public float LogicalX => currentX;
    /// <summary>Jump height above the road (logical Y).</summary>
    public float Height => currentY;
    public bool IsAirborne => !grounded;
    /// <summary>SmoothDamp lane velocity normalised to -1..1 (drives the camera counter-roll).</summary>
    public float LaneVelocityNormalized => Mathf.Clamp(velocityX / 22f, -1f, 1f);
    public float HalfWidth => playerHalfWidth;
    public float HalfDepth => playerHalfDepth;
    public bool IsInvulnerable => invulnTimer > 0f;

    private void Awake()
    {
        laneIndex = laneCount / 2;
        currentX = LaneX(laneIndex);
        currentY = 0f;
        verticalVelocity = 0f;
        grounded = true;
        ApplyWorldPosition();

        if (visualPivot == null)
        {
            visualPivot = transform;
        }

        kikiRenderers.Clear();
        // Only Kiki's own meshes blink during invulnerability — never the fever aura or the particle FX.
        Renderer[] allRenderers = GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < allRenderers.Length; i++)
        {
            Renderer r = allRenderers[i];
            if (r == null || r is ParticleSystemRenderer)
            {
                continue;
            }
            if (r.gameObject.name == "FeverAura")
            {
                continue;
            }
            if (r.transform != visualPivot && !r.transform.IsChildOf(visualPivot))
            {
                continue;
            }
            kikiRenderers.Add(r);
        }

        PlayAnim(StateIdle);
    }

    private float LaneX(int index)
    {
        return (index - (laneCount - 1) * 0.5f) * laneWidth;
    }

    /// <summary>
    /// Shows one of the 10 Plumberry characters (v1.1.3) and swaps the animator to it, then re-plays the
    /// current Idle/Run/Pain state. index = CharacterCatalog.All index; out-of-range falls back to 0 (Kiki).
    /// </summary>
    public void ApplyCharacter(int index)
    {
        if (characterModels == null || characterModels.Length == 0)
        {
            return;
        }
        if (index < 0 || index >= characterModels.Length)
        {
            index = 0;
        }
        for (int i = 0; i < characterModels.Length; i++)
        {
            if (characterModels[i] == null)
            {
                continue;
            }
            bool active = i == index;
            if (characterModels[i].activeSelf != active)
            {
                characterModels[i].SetActive(active);
            }
        }
        if (characterAnimators != null && index < characterAnimators.Length && characterAnimators[index] != null)
        {
            kikiAnimator = characterAnimators[index];
        }
        // A previous invulnerability blink may have left renderers disabled; make the chosen model visible.
        for (int i = 0; i < kikiRenderers.Count; i++)
        {
            if (kikiRenderers[i] != null)
            {
                kikiRenderers[i].enabled = true;
            }
        }
        renderersVisible = true;
        PlayAnim(currentStateHash);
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
        dragAccumY = 0f;
        pointerDown = false;
        currentY = 0f;
        verticalVelocity = 0f;
        grounded = true;
        jumpCooldownTimer = 0f;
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
        // Logical lane X + jump height + shared 3D track curve offset (bend X + hill Y) at the player's z = 0.
        transform.position = new Vector3(
            currentX + TrackCurve.OffsetX(0f),
            currentY + TrackCurve.OffsetY(0f),
            0f);
    }

    private void UpdateDust(bool running, float speedT)
    {
        if (dustEffect == null)
        {
            return;
        }

        ParticleSystem.EmissionModule emission = dustEffect.emission;
        emission.rateOverTime = running && grounded ? Mathf.Lerp(10f, 24f, speedT) : 0f;

        if (running && grounded)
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

        float dt = Time.deltaTime;
        UpdateJump(dt);
        ApplyWorldPosition();

        UpdateTilt(velocityX);
        UpdateHop(true);
        UpdateInvulnerability();
        UpdatePainAnim();
        UpdateDust(true, GameManager.Instance.DifficultyT);
    }

    private void UpdateJump(float dt)
    {
        if (jumpCooldownTimer > 0f)
        {
            jumpCooldownTimer -= dt;
        }
        if (grounded)
        {
            return;
        }

        verticalVelocity -= jumpGravity * dt;
        currentY += verticalVelocity * dt;
        if (currentY <= 0f)
        {
            currentY = 0f;
            verticalVelocity = 0f;
            grounded = true;
            jumpCooldownTimer = jumpCooldown;
            if (dustEffect != null)
            {
                dustEffect.Play();
            }
        }
    }

    /// <summary>Starts a jump when grounded. Obstacles below the jump apex are cleared.</summary>
    public bool TryJump()
    {
        if (isDead || !grounded || jumpCooldownTimer > 0f)
        {
            return false;
        }
        if (GameManager.Instance == null || GameManager.Instance.CurrentState != GameState.Playing)
        {
            return false;
        }
        grounded = false;
        verticalVelocity = jumpVelocity;
        if (soundFx != null)
        {
            soundFx.PlayJump();
        }
        VibrationHelper.Tap();
        return true;
    }

    private void HandleInput()
    {
        bool swipeJump = SettingsStore.SwipeJumpOn;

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
                dragAccumY = 0f;
                pointerStartPos = touch.position;
                pointerDownTime = Time.unscaledTime;
                pointerMoved = false;
            }
            else if (touch.phase == TouchPhase.Moved && pointerDown)
            {
                float normalizedDx = touch.deltaPosition.x / Mathf.Max(1f, (float)Screen.width);
                float normalizedDy = touch.deltaPosition.y / Mathf.Max(1f, (float)Screen.height);
                if (Vector2.Distance(touch.position, pointerStartPos) > Screen.width * 0.03f)
                {
                    pointerMoved = true;
                }
                AccumulateDrag(normalizedDx);
                if (swipeJump)
                {
                    AccumulateVerticalDrag(normalizedDy);
                }
            }
            else if (touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled)
            {
                if (touch.phase == TouchPhase.Ended && pointerDown && !swipeJump && !pointerMoved
                    && (Time.unscaledTime - pointerDownTime) < 0.4f)
                {
                    TryJump();
                }
                pointerDown = false;
                dragAccum = 0f;
                dragAccumY = 0f;
            }
        }
        else
        {
            // Mouse fallback for the Unity editor / desktop.
            if (Input.GetMouseButtonDown(0))
            {
                if (Input.mousePosition.y <= Screen.height * 0.80f)
                {
                    pointerDown = true;
                    dragAccum = 0f;
                    dragAccumY = 0f;
                    lastMousePosition = Input.mousePosition;
                    pointerStartPos = Input.mousePosition;
                    pointerDownTime = Time.unscaledTime;
                    pointerMoved = false;
                }
            }
            else if (Input.GetMouseButton(0) && pointerDown)
            {
                Vector2 current = Input.mousePosition;
                float normalizedDx = (current.x - lastMousePosition.x) / Mathf.Max(1f, (float)Screen.width);
                float normalizedDy = (current.y - lastMousePosition.y) / Mathf.Max(1f, (float)Screen.height);
                lastMousePosition = current;
                if (Vector2.Distance(current, pointerStartPos) > Screen.width * 0.03f)
                {
                    pointerMoved = true;
                }
                AccumulateDrag(normalizedDx);
                if (swipeJump)
                {
                    AccumulateVerticalDrag(normalizedDy);
                }
            }
            else if (Input.GetMouseButtonUp(0))
            {
                if (pointerDown && !swipeJump && !pointerMoved && (Time.unscaledTime - pointerDownTime) < 0.4f)
                {
                    TryJump();
                }
                pointerDown = false;
                dragAccum = 0f;
                dragAccumY = 0f;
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
        if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.Space))
        {
            TryJump();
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

    private void AccumulateVerticalDrag(float normalizedDy)
    {
        dragAccumY += normalizedDy;
        if (dragAccumY >= swipeUpThreshold)
        {
            dragAccumY = 0f;
            TryJump();
        }
        else if (dragAccumY < -swipeUpThreshold)
        {
            dragAccumY = 0f;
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

        if (running && grounded)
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
        currentStateHash = stateHash;
        if (kikiAnimator != null && kikiAnimator.runtimeAnimatorController != null)
        {
            kikiAnimator.Play(stateHash, 0, 0f);
        }
    }

    /// <summary>
    /// Called by ObstacleMover after its swept z-interval overlaps the player's z-span.
    /// Both the lane X and the obstacle height are compared in logical space (no curve error).
    /// Fever mode makes Kiki invincible (obstacles pass through) and a jump above the obstacle
    /// top clears it. Returns true when the hit was accepted.
    /// </summary>
    public bool TryHitObstacle(float obstacleLogicalX, float obstacleHalfWidth, float obstacleLogicalZ, float obstacleHalfDepth, float obstacleTopHeight)
    {
        if (isDead || GameManager.Instance == null || GameManager.Instance.CurrentState != GameState.Playing)
        {
            return false;
        }
        if (GameManager.Instance.FeverActive)
        {
            return false;
        }
        if (invulnTimer > 0f)
        {
            return false;
        }
        if (currentY > obstacleTopHeight - 0.06f)
        {
            return false;
        }
        if (Mathf.Abs(LogicalX - obstacleLogicalX) > HalfWidth + obstacleHalfWidth)
        {
            return false;
        }
        if (Mathf.Abs(Z - obstacleLogicalZ) > HalfDepth + obstacleHalfDepth)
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
