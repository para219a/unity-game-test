using UnityEngine;

/// <summary>
/// Scrolls the road/curb UV offset with the current world speed so stripes move at the same speed as obstacles.
/// seq 645 #6: the offset increases so the road pattern flows TOWARD the player (-Z) — Kiki runs forward.
/// The offset is wrapped to [0,1) every frame (review #7).
/// </summary>
[RequireComponent(typeof(Renderer))]
public class RoadScroller : MonoBehaviour
{
    [SerializeField] private float worldLengthPerTile = 8f;
    [SerializeField] private float fallbackSpeed = 4f;
    [SerializeField] private string baseMapProperty = "_BaseMap";
    [SerializeField] private string fallbackMapProperty = "_MainTex";

    private Material targetMaterial;
    private int texturePropertyId;
    private Vector2 currentOffset;

    private void Awake()
    {
        Renderer roadRenderer = GetComponent<Renderer>();
        if (roadRenderer == null)
        {
            return;
        }

        targetMaterial = roadRenderer.material;
        if (targetMaterial.HasProperty(baseMapProperty))
        {
            texturePropertyId = Shader.PropertyToID(baseMapProperty);
        }
        else
        {
            texturePropertyId = Shader.PropertyToID(fallbackMapProperty);
        }

        currentOffset = targetMaterial.GetTextureOffset(texturePropertyId);
    }

    private void Update()
    {
        if (targetMaterial == null)
        {
            return;
        }

        GameManager gm = GameManager.Instance;
        if (gm == null)
        {
            return;
        }

        if (gm.CurrentState != GameState.Playing && gm.CurrentState != GameState.Ready)
        {
            return;
        }

        float speed = gm.CurrentState == GameState.Playing ? gm.WorldSpeed : fallbackSpeed;
        if (speed <= 0f)
        {
            return;
        }

        // UV v grows with logical +Z. Adding to the offset moves the pattern toward -Z (toward the player),
        // which reads as the rabbit running forward along the road.
        float delta = (speed / Mathf.Max(0.01f, worldLengthPerTile)) * Time.deltaTime;
        currentOffset.y += delta;
        // Review #7: keep UV offsets wrapped to 0..1 instead of growing forever.
        currentOffset.y = Mathf.Repeat(currentOffset.y, 1f);
        currentOffset.x = Mathf.Repeat(currentOffset.x, 1f);
        targetMaterial.SetTextureOffset(texturePropertyId, currentOffset);
    }
}
