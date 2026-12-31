using UnityEngine;

/// <summary>Slow distant parallax: clouds drift gently side-to-side and bob a little.</summary>
public class CloudDrift : MonoBehaviour
{
    [SerializeField] private float driftRange = 5f;
    [SerializeField] private float driftSpeed = 0.25f;
    [SerializeField] private float bobAmplitude = 0.45f;
    [SerializeField] private float bobSpeed = 0.5f;

    private Vector3 basePosition;
    private float seed;

    private void Start()
    {
        basePosition = transform.position;
        seed = transform.position.x * 0.11f + transform.position.z * 0.05f;
    }

    private void Update()
    {
        float t = Time.time;
        transform.position = basePosition + new Vector3(
            Mathf.Sin(t * driftSpeed + seed) * driftRange,
            Mathf.Sin(t * bobSpeed + seed * 1.7f) * bobAmplitude,
            0f);
    }
}
