using System.Collections;
using UnityEngine;

public class CameraController : MonoBehaviour
{
    [Header("Follow")]
    [SerializeField] private Transform target;
    [SerializeField] private Vector3 offset = new Vector3(0f, 5.5f, -9.5f);
    [SerializeField] private float followSmooth = 8f;
    [SerializeField] private bool lockY = true;
    [SerializeField] private bool lockZ = true;

    [Header("Game Over Shake")]
    [SerializeField] private float shakeDuration = 0.28f;
    [SerializeField] private float shakeMagnitude = 0.35f;

    private Coroutine shakeCoroutine;
    private Vector3 shakeOffset;

    private void LateUpdate()
    {
        if (target == null)
        {
            return;
        }

        Vector3 desired = new Vector3(
            target.position.x + offset.x,
            lockY ? offset.y : target.position.y + offset.y,
            lockZ ? offset.z : target.position.z + offset.z
        );

        Vector3 smoothed = Vector3.Lerp(
            transform.position - shakeOffset,
            desired,
            1f - Mathf.Exp(-followSmooth * Time.deltaTime)
        );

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
