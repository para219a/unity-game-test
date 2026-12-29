using UnityEngine;

public class ObstacleMover : MonoBehaviour
{
    [SerializeField] private float moveSpeed = 16f;
    [SerializeField] private float destroyZ = -12f;

    public void Initialize(float speed, float despawnZ)
    {
        moveSpeed = speed;
        destroyZ = despawnZ;
    }

    private void Update()
    {
        if (GameManager.Instance != null && GameManager.Instance.CurrentState != GameState.Playing)
        {
            return;
        }

        transform.Translate(Vector3.back * (moveSpeed * Time.deltaTime), Space.World);

        if (transform.position.z < destroyZ)
        {
            Destroy(gameObject);
        }
    }
}
