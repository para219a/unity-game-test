using UnityEngine;

/// <summary>Gently bobs and sways a hot-air balloon with its original position as the base.</summary>
public class BalloonBobber : MonoBehaviour
{
    [SerializeField] private float bobAmplitude = 0.55f;
    [SerializeField] private float bobSpeed = 0.8f;
    [SerializeField] private float swayAmplitude = 0.8f;
    [SerializeField] private float swaySpeed = 0.35f;

    private Vector3 basePosition;
    private float seed;

    private void Start()
    {
        basePosition = transform.position;
        seed = (transform.position.x * 0.13f) + (transform.position.z * 0.07f);
    }

    private void Update()
    {
        if (GameManager.Instance != null)
        {
            GameState state = GameManager.Instance.CurrentState;
            if (state == GameState.Paused || state == GameState.GameOver)
            {
                return;
            }
        }

        float t = Time.time;
        transform.position = basePosition + new Vector3(
            Mathf.Sin(t * swaySpeed + seed) * swayAmplitude,
            Mathf.Sin(t * bobSpeed + seed) * bobAmplitude,
            0f);
    }
}
