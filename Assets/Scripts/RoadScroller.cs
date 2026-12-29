using UnityEngine;

[RequireComponent(typeof(Renderer))]
public class RoadScroller : MonoBehaviour
{
    [SerializeField] private float baseScrollSpeed = 2.0f;
    [SerializeField] private bool scaleWithDifficulty = true;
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

        if (GameManager.Instance != null && GameManager.Instance.CurrentState != GameState.Playing)
        {
            return;
        }

        float difficulty = (scaleWithDifficulty && GameManager.Instance != null)
            ? GameManager.Instance.DifficultyMultiplier
            : 1f;

        currentOffset.y -= baseScrollSpeed * difficulty * Time.deltaTime;
        targetMaterial.SetTextureOffset(texturePropertyId, currentOffset);
    }
}
