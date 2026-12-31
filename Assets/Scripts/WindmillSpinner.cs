using UnityEngine;

/// <summary>Spins the windmill blades around their local Z (camera-facing) axis.</summary>
public class WindmillSpinner : MonoBehaviour
{
    [SerializeField] private float degreesPerSecond = 42f;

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

        transform.Rotate(0f, 0f, degreesPerSecond * Time.deltaTime, Space.Self);
    }
}
