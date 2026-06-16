using UnityEngine;
using System.Collections.Generic;
using CesiumForUnity;
using Unity.Mathematics;
using System.Collections;

[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class SpillPolygonRenderer : MonoBehaviour 
{
    public static float ReferenceHigh = 0f;

    private Mesh mesh;
    private List<Vector3> currentLocalVertices = new List<Vector3>();
    private Coroutine morphCoroutine;
    private Material currentMaterial;

    void Awake()
    {
        mesh = new Mesh();
        GetComponent<MeshFilter>().mesh = mesh;
    }

    // Inicializa a primeira forma da mancha no frame zero
    public void RenderPolygon(List<Vector2> latLons, Color spillColor, double height, int layerIndex) 
    {
        currentLocalVertices = CalculateLocalVertices(latLons, height);
        BuildMesh(currentLocalVertices);

        if (layerIndex == 0)
        {
            ReferenceHigh = transform.position.y;
        }

        MeshRenderer mr = GetComponent<MeshRenderer>();
        if (currentMaterial == null)
        {
            SpillManager manager = FindObjectOfType<SpillManager>();
            Shader decalShader = (manager != null && manager.spillDecalShader != null) ? manager.spillDecalShader : Shader.Find("Custom/SpillDecalShader");
            if (decalShader != null)
            {
                currentMaterial = new Material(decalShader);
                // Usamos a queue normal de transparência. O ZTest LEqual e o Offset 
                // do novo shader garantem que a mancha se cola à água como um autocolante (decalque)
                // sem Z-fighting, sem aparecer debaixo de água e sem cortar montanhas à frente!
                currentMaterial.renderQueue = 3000 + layerIndex;
            }
            else
            {
                currentMaterial = new Material(Shader.Find("Sprites/Default"));
                currentMaterial.renderQueue = 3000 + layerIndex;
            }

            mr.material = currentMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }
        currentMaterial.color = spillColor;
    }

    // Dispara a animação contínua. Transforma os vértices locais sem mexer na âncora de georreferenciação
    public void MorphToNewShape(List<Vector2> targetLatLons, double height, float duration)
    {
        List<Vector3> targetLocalVertices = CalculateLocalVertices(targetLatLons, height);

        if (morphCoroutine != null) StopCoroutine(morphCoroutine);
        morphCoroutine = StartCoroutine(MorphRoutine(targetLocalVertices, duration));
    }

    private IEnumerator MorphRoutine(List<Vector3> targetVertices, float duration)
    {
        float time = 0;

        // Equaliza o número de vértices entre os frames de dados para evitar rasgos visuais
        MatchVertexCount(currentLocalVertices, targetVertices);

        // Alinha os índices para evitar a rotação ou torção da mancha
        AlignVertices(currentLocalVertices, targetVertices);

        List<Vector3> startVertices = new List<Vector3>(currentLocalVertices);

        while (time < duration)
        {
            time += Time.deltaTime;
            float progress = Mathf.Clamp01(time / duration);

            // Move os vértices locais de forma linear e suave para velocidade constante
            for (int i = 0; i < currentLocalVertices.Count; i++)
            {
                currentLocalVertices[i] = Vector3.Lerp(startVertices[i], targetVertices[i], progress);
            }

            BuildMesh(currentLocalVertices);
            yield return null;
        }

        currentLocalVertices = new List<Vector3>(targetVertices);
        BuildMesh(currentLocalVertices);
    }

    // Calcula a posição exata que as novas coordenadas Lat/Lon devem ter em relação ao transform local fixo
    private List<Vector3> CalculateLocalVertices(List<Vector2> latLons, double height)
    {
        CesiumGeoreference georef = FindObjectOfType<CesiumGeoreference>();
        List<Vector3> vertices = new List<Vector3>();

        foreach (var pos in latLons) {
            double3 ecef = CesiumWgs84Ellipsoid.LongitudeLatitudeHeightToEarthCenteredEarthFixed(new double3(pos.y, pos.x, height));
            double3 vWorldDouble = georef.TransformEarthCenteredEarthFixedPositionToUnity(ecef);
            Vector3 vWorld = new Vector3((float)vWorldDouble.x, (float)vWorldDouble.y, (float)vWorldDouble.z);
            
            // O segredo está aqui: Converte para o espaço local relativo da mancha que está estática na sua origem
            vertices.Add(transform.InverseTransformPoint(vWorld));
        }
        return vertices;
    }

    private void BuildMesh(List<Vector3> vertices)
    {
        if (vertices.Count < 3) return;

        mesh.Clear();
        mesh.vertices = vertices.ToArray();

        // Criar triângulos frente e verso (double-sided) para garantir que o MeshCollider
        // detete colisões independentemente do sentido dos vértices (clockwise / counter-clockwise)
        int[] triangles = new int[(vertices.Count - 2) * 3 * 2];
        for (int i = 0; i < vertices.Count - 2; i++) {
            // Lado 1 (Frente)
            triangles[i * 6] = 0;
            triangles[i * 6 + 1] = i + 1;
            triangles[i * 6 + 2] = i + 2;

            // Lado 2 (Verso)
            triangles[i * 6 + 3] = 0;
            triangles[i * 6 + 4] = i + 2;
            triangles[i * 6 + 5] = i + 1;
        }
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        // Garantir e atualizar o MeshCollider para permitir deteção de Raycast (Hover/Cliques)
        MeshCollider col = GetComponent<MeshCollider>();
        if (col == null)
        {
            col = gameObject.AddComponent<MeshCollider>();
        }
        col.sharedMesh = null; // Força a atualização/rebake físico no Unity
        col.sharedMesh = mesh;
    }

    private void MatchVertexCount(List<Vector3> src, List<Vector3> dst)
    {
        if (src.Count < 3 || dst.Count < 3) return;

        if (src.Count < dst.Count)
        {
            SubdivideToMatch(src, dst.Count);
        }
        else if (dst.Count < src.Count)
        {
            SubdivideToMatch(dst, src.Count);
        }
    }

    private void SubdivideToMatch(List<Vector3> poly, int targetCount)
    {
        while (poly.Count < targetCount)
        {
            int longestEdgeIndex = 0;
            float maxSqDist = -1f;

            for (int i = 0; i < poly.Count; i++)
            {
                Vector3 p1 = poly[i];
                Vector3 p2 = poly[(i + 1) % poly.Count];
                float sqDist = (p2 - p1).sqrMagnitude;
                if (sqDist > maxSqDist)
                {
                    maxSqDist = sqDist;
                    longestEdgeIndex = i;
                }
            }

            Vector3 midpoint = (poly[longestEdgeIndex] + poly[(longestEdgeIndex + 1) % poly.Count]) * 0.5f;
            poly.Insert(longestEdgeIndex + 1, midpoint);
        }
    }

    private void AlignVertices(List<Vector3> src, List<Vector3> dst)
    {
        if (src.Count != dst.Count || src.Count < 3) return;

        int count = src.Count;
        int bestShift = 0;
        float minTotalSqDist = float.MaxValue;

        for (int shift = 0; shift < count; shift++)
        {
            float totalSqDist = 0f;
            for (int i = 0; i < count; i++)
            {
                totalSqDist += (src[i] - dst[(i + shift) % count]).sqrMagnitude;
            }

            if (totalSqDist < minTotalSqDist)
            {
                minTotalSqDist = totalSqDist;
                bestShift = shift;
            }
        }

        if (bestShift > 0)
        {
            List<Vector3> shifted = new List<Vector3>(count);
            for (int i = 0; i < count; i++)
            {
                shifted.Add(dst[(i + bestShift) % count]);
            }
            for (int i = 0; i < count; i++)
            {
                dst[i] = shifted[i];
            }
        }
    }

    /// <summary>
    /// Calcula a área em metros quadrados da mancha de óleo baseando-se nos seus vértices locais 3D.
    /// Como as coordenadas do Unity estão em metros reais, a projeção XZ dá-nos o valor exato no plano.
    /// </summary>
    public float GetCurrentArea()
    {
        if (currentLocalVertices == null || currentLocalVertices.Count < 3) return 0f;

        double area = 0;
        int n = currentLocalVertices.Count;
        for (int i = 0; i < n; i++)
        {
            Vector3 current = currentLocalVertices[i];
            Vector3 next = currentLocalVertices[(i + 1) % n];
            // Fórmula de Shoelace (Gauss) no plano XZ
            area += (double)current.x * next.z - (double)next.x * current.z;
        }

        return (float)(System.Math.Abs(area) * 0.5f);
    }
}