using UnityEngine;

[RequireComponent(typeof(Collider))]
public class PlayerController : MonoBehaviour
{
    [Header("Movement")]
    [SerializeField] private float moveSpeed = 12f;
    [SerializeField] private float dragSensitivity = 0.025f;
    [SerializeField] private float smoothTime = 14f;
    [SerializeField] private float roadHalfWidth = 4.2f;

    [Header("Tilt / Roll Visual")]
    [SerializeField] private Transform visualModel;
    [SerializeField] private float maxTiltAngle = 24f;
    [SerializeField] private float tiltSmooth = 10f;

    [Header("Collision")]
    [SerializeField] private string obstacleTag = "Obstacle";
    [SerializeField] private ParticleSystem crashEffect;
    [SerializeField] private AudioSource crashAudioSource;
    [SerializeField] private AudioClip crashClip;

    private float targetX;
    private float currentTilt;
    private bool isDragging;
    private Vector2 lastPointerPosition;
    private bool isDead;

    private void Awake()
    {
        targetX = transform.position.x;

        if (visualModel == null)
        {
            visualModel = transform;
        }
    }

    private void Update()
    {
        if (isDead)
        {
            return;
        }

        if (GameManager.Instance != null && GameManager.Instance.CurrentState != GameState.Playing)
        {
            UpdateTilt(0f);
            return;
        }

        float horizontalDelta = ReadKeyboardDelta() + ReadPointerDragDelta();
        targetX = Mathf.Clamp(targetX + horizontalDelta, -roadHalfWidth, roadHalfWidth);

        Vector3 position = transform.position;
        float prevX = position.x;
        position.x = Mathf.Lerp(position.x, targetX, 1f - Mathf.Exp(-smoothTime * Time.deltaTime));
        transform.position = position;

        float velocityX = Time.deltaTime > 0f ? (position.x - prevX) / Time.deltaTime : 0f;
        UpdateTilt(velocityX);
    }

    private float ReadKeyboardDelta()
    {
        float input = Input.GetAxisRaw("Horizontal");
        return input * moveSpeed * Time.deltaTime;
    }

    private float ReadPointerDragDelta()
    {
        if (Input.touchCount > 0)
        {
            Touch touch = Input.GetTouch(0);
            if (touch.phase == TouchPhase.Moved)
            {
                return touch.deltaPosition.x * dragSensitivity;
            }
            return 0f;
        }

        if (Input.GetMouseButtonDown(0))
        {
            isDragging = true;
            lastPointerPosition = Input.mousePosition;
        }
        else if (Input.GetMouseButton(0) && isDragging)
        {
            Vector2 current = Input.mousePosition;
            float deltaX = current.x - lastPointerPosition.x;
            lastPointerPosition = current;
            return deltaX * dragSensitivity;
        }
        else if (Input.GetMouseButtonUp(0))
        {
            isDragging = false;
        }

        return 0f;
    }

    private void UpdateTilt(float velocityX)
    {
        if (visualModel == null)
        {
            return;
        }

        float normalized = Mathf.Clamp(velocityX / Mathf.Max(0.01f, moveSpeed), -1f, 1f);
        float desiredTilt = -normalized * maxTiltAngle;
        currentTilt = Mathf.Lerp(currentTilt, desiredTilt, 1f - Mathf.Exp(-tiltSmooth * Time.deltaTime));
        visualModel.localRotation = Quaternion.Euler(0f, 0f, currentTilt);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (isDead || other == null || !other.CompareTag(obstacleTag))
        {
            return;
        }

        isDead = true;

        if (crashEffect != null)
        {
            crashEffect.transform.position = transform.position;
            crashEffect.Play();
        }

        if (crashAudioSource != null && crashClip != null)
        {
            crashAudioSource.PlayOneShot(crashClip);
        }

        if (GameManager.Instance != null)
        {
            GameManager.Instance.GameOver();
        }
    }
}
