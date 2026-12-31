using UnityEngine;

/// <summary>
/// Re-bends a long strip mesh (road / curbs / ground) along TrackCurve every frame.
/// The mesh is authored straight in logical space; only vertex X/Y change (Z stays fixed),
/// so ~250 vertices per object are updated per frame — negligible cost.
/// </summary>
[RequireComponent(typeof(MeshFilter))]
public class CurvedGridMesh : MonoBehaviour
{
    private Mesh mesh;
    private Vector3[] baseVertices;
    private Vector3[] workVertices;

    private void Awake()
    {
        CacheMesh();
        ApplyNow();
    }

    private void CacheMesh()
    {
        if (mesh != null)
        {
            return;
        }
        MeshFilter filter = GetComponent<MeshFilter>();
        if (filter == null || filter.sharedMesh == null)
        {
            return;
        }
        mesh = filter.mesh; // runtime instance
        baseVertices = mesh.vertices;
        workVertices = new Vector3[baseVertices.Length];
    }

    private void LateUpdate()
    {
        ApplyNow();
    }

    public void ApplyNow()
    {
        CacheMesh();
        if (mesh == null || baseVertices == null)
        {
            return;
        }

        float phase = TrackCurve.Phase;
        for (int i = 0; i < baseVertices.Length; i++)
        {
            Vector3 v = baseVertices[i];
            workVertices[i] = new Vector3(
                v.x + TrackCurve.OffsetXAt(v.z, phase),
                v.y + TrackCurve.OffsetYAt(v.z, phase),
                v.z);
        }
        mesh.vertices = workVertices;
        mesh.bounds = new Bounds(new Vector3(0f, 0f, 100f), new Vector3(140f, 70f, 320f));
    }
}
