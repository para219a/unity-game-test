using System.Collections;
using UnityEngine;

/// <summary>
/// Fixed-angle portrait runner camera. Follows the player slightly on X and adds a
/// short screen-shake on collision. Camera rotation/orientation is explicitly portrait-upright.
/// </summary>
public class CameraController : MonoBehaviour
{
    [Header("Follow")]
    [SerializeField] private Transform target;
    [SerializeField] private Vector3 offset = new Vector3(0f, 2.8f, -7.5f);
    [SerializeField] private float followXFactor = 0.42f;
    [SerializeField] private float followSmooth = 8f;

    [Header("Game Over Shake")]
    [SerializeField] private float shakeDuration = 0.30f;
    [SerializeField] private float shakeMagnitude = 0.38f;

    private Coroutine shakeCoroutine;
    private Vector3 shakeOffset;
    private Vector3 basePosition;

    private void Awake()
    {
        ensureUpright();
        basePosition = new Vector3(offset.x, offset.y, offset.z);
        transform.position = basePosition;
    }

    private void ensureUpright()
    {
        // Explicitly keep the camera upright (never rolled 180 degrees).
        transform.rotation = Quaternion.Euler(8f, 0f, 0f);
        Camera cam = GetComponent<Camera>();
        if (cam != null)
        {
            cam.orthographic = false;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 260f;
            cam.allowHDR = false;
            cam.allowMSAA = true;
        }
    }

    private void LateUpdate()
    {
        Vector3 desired = basePosition;
        if (target != null)
        {
            desired.x = target.position.x * followXFactor;
        }

        Vector3 smoothed = Vector3.Lerp(
            transform.position - shakeOffset,
            desired,
            1f - Mathf.Exp(-followSmooth * Time.deltaTime));

        transform.position = smoothed + shakeOffset;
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
