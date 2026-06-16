using UnityEngine;
using System.Collections.Generic;
using CesiumForUnity;
using Unity.Mathematics;

/// <summary>
/// Cria e gere um "manto" (grelha) de setas que apontam na direção das correntes marítimas.
/// As setas são georreferenciadas com CesiumGlobeAnchor para acompanhar a curvatura da Terra e Origin Shift.
/// </summary>
public class SpillCurrentsGrid : MonoBehaviour
{
    [Header("Configurações das Setas")]
    [Tooltip("O prefab da seta 3D para indicar a direção da corrente.")]
    public GameObject arrowPrefab;

    [Tooltip("Espaçamento entre as setas no manto (em metros).")]
    public float gridSpacing = 80.0f;

    [Tooltip("Distância (raio) ao redor da mancha de óleo onde as setas devem ser desenhadas (em metros).")]
    public float detectionRadius = 300.0f;

    [Tooltip("Offset vertical adicional (em metros) acima da água para evitar Z-fighting.")]
    public float heightOffset = 0.2f;

    [Tooltip("Escala das setas no mundo.")]
    public Vector3 arrowScale = Vector3.one;

    [Tooltip("Número máximo de setas que podem ser criadas no manto.")]
    public int maxArrowsLimit = 300;

    [Tooltip("Cor das setas (Overlay).")]
    public Color arrowColor = Color.cyan;

    [Tooltip("Inverte a direção das setas (útil se o modelo 3D tiver o pivot invertido).")]
    public bool invertDirection = false;

    [Header("Escala Dinâmica por Área")]
    [Tooltip("Ativa o redimensionamento dinâmico das setas com base na área da mancha.")]
    public bool enableDynamicScale = true;

    [Tooltip("Área de referência (em metros quadrados) onde a escala das setas é exatamente 1.0.")]
    public float referenceArea = 5000000.0f; // 5 km²

    [Tooltip("Escala mínima permitida para o contentor das setas.")]
    public float minScaleLimit = 0.1f;

    [Tooltip("Escala máxima permitida para o contentor das setas.")]
    public float maxScaleLimit = 3.0f;

    [Header("Estado Visual")]
    [Tooltip("Define se o manto de setas está visível.")]
    public bool showArrows = true;

    [Header("Referências")]
    [Tooltip("Referência ao SpillManager. Se nulo, tenta encontrar automaticamente.")]
    public SpillManager spillManager;

    private List<GameObject> spawnedArrows = new List<GameObject>();
    private List<GameObject> arrowPool = new List<GameObject>();
    private Material overlayMaterial;

    private void Start()
    {
        if (spillManager == null)
        {
            spillManager = FindObjectOfType<SpillManager>();
        }
        InitializeMaterial();
    }

    private void InitializeMaterial()
    {
        Shader overlayShader = (spillManager != null && spillManager.overlayShader != null) ? spillManager.overlayShader : Shader.Find("Custom/OverlayShader");
        if (overlayShader != null)
        {
            overlayMaterial = new Material(overlayShader);
            overlayMaterial.color = arrowColor;
        }
        else
        {
            overlayMaterial = new Material(Shader.Find("Sprites/Default"));
            overlayMaterial.color = arrowColor;
        }
    }

    /// <summary>
    /// Ativa ou desativa a visualização das setas.
    /// </summary>
    public void SetShowArrows(bool show)
    {
        showArrows = show;
        Debug.Log($"[SpillCurrentsGrid] SetShowArrows({show}) chamada. showArrows: {showArrows}");
        
        if (spillManager == null)
        {
            spillManager = FindObjectOfType<SpillManager>();
        }

        if (!showArrows)
        {
            ClearGrid();
        }
        else if (spillManager != null)
        {
            UpdateGrid(spillManager.CurrentStep);
        }
    }

    /// <summary>
    /// Limpa e esconde todas as setas ativas (devolvendo-as ao pool).
    /// </summary>
    public void ClearGrid()
    {
        Debug.Log($"[SpillCurrentsGrid] ClearGrid chamada. spawnedArrows={spawnedArrows.Count}, arrowPool={arrowPool.Count}");
        foreach (var arrow in spawnedArrows)
        {
            if (arrow != null)
            {
                Destroy(arrow);
            }
        }
        spawnedArrows.Clear();

        foreach (var arrow in arrowPool)
        {
            if (arrow != null)
            {
                Destroy(arrow);
            }
        }
        arrowPool.Clear();
    }

    /// <summary>
    /// Updates the positions and rotations of the arrows based on the spill behavior in the current timestep.
    /// </summary>
    public void UpdateGrid(int stepIndex)
    {
        if (!showArrows || spillManager == null || spillManager.loader == null || spillManager.georeference == null)
        {
            Debug.Log($"[SpillCurrentsGrid] UpdateGrid saindo mais cedo. showArrows={showArrows}, hasSpillManager={spillManager != null}, hasLoader={spillManager?.loader != null}, hasGeoref={spillManager?.georeference != null}");
            ClearGrid();
            return;
        }

        if (arrowPrefab == null)
        {
            Debug.LogWarning("[SpillCurrentsGrid] Prefab de seta não associado no Inspector!");
            return;
        }

        Transform container = GetOrCreateContainer();
        if (container == null) return;

        // 1. Encontrar todos os renderizadores de mancha ativos na cena
        var renderers = FindObjectsOfType<SpillPolygonRenderer>();
        if (renderers.Length == 0)
        {
            ClearGrid();
            return;
        }

        // Encontrar a altura Y da primeira mancha de óleo no Unity space (a mais baixa)
        float referenceY = 0f;
        SpillPolygonRenderer firstSpr = null;
        foreach (var spr in renderers)
        {
            if (firstSpr == null || spr.transform.position.y < firstSpr.transform.position.y)
            {
                firstSpr = spr;
            }
        }
        if (firstSpr != null)
        {
            referenceY = firstSpr.transform.position.y;
        }
        else
        {
            referenceY = (float)(SpillManager.spillPlaneHeight - spillManager.georeference.height);
        }

        // 2. Coletar as posições reais dos vértices no mundo do Unity (lido diretamente das meshes instanciadas)
        List<Vector3> localPoints = new List<Vector3>();
        float maxArea = 0f;
        foreach (var spr in renderers)
        {
            MeshFilter mf = spr.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;

            Vector3[] vertices = mf.sharedMesh.vertices;
            Transform t = spr.transform;

            foreach (var v in vertices)
            {
                // Converte de espaço local da mancha para coordenadas globais do Unity
                localPoints.Add(t.TransformPoint(v));
            }

            // Calcular a maior área
            float area = spr.GetCurrentArea();
            if (area > maxArea)
            {
                maxArea = area;
            }
        }

        if (localPoints.Count == 0)
        {
            ClearGrid();
            return;
        }

        // 3. Calcular o fator de escala dinâmico com base na maior mancha
        float scaleFactor = 1.0f;
        if (enableDynamicScale && referenceArea > 0f && maxArea > 0f)
        {
            scaleFactor = Mathf.Sqrt(maxArea / referenceArea);
            scaleFactor = Mathf.Clamp(scaleFactor, minScaleLimit, maxScaleLimit);
        }

        // Multiplicar proporcionalmente o spacing, o detection radius e a escala visual das setas
        float activeGridSpacing = gridSpacing * scaleFactor;
        float activeDetectionRadius = detectionRadius * scaleFactor;
        Vector3 activeArrowScale = arrowScale * scaleFactor;

        // 4. Determinar a direção de movimento (corrente) e o ângulo de Yaw local (ENU)
        Vector3 driftDir = GetDriftDirection(stepIndex);
        if (invertDirection)
        {
            driftDir = -driftDir;
        }
        float yawAngle = Mathf.Atan2(driftDir.x, driftDir.z) * Mathf.Rad2Deg;

        // 5. Calcular o Bounding Box no Unity world space expandido pelo raio de deteção dinâmico
        float minX = float.MaxValue;
        float maxX = float.MinValue;
        float minZ = float.MaxValue;
        float maxZ = float.MinValue;

        foreach (var p in localPoints)
        {
            if (p.x < minX) minX = p.x;
            if (p.x > maxX) maxX = p.x;
            if (p.z < minZ) minZ = p.z;
            if (p.z > maxZ) maxZ = p.z;
        }

        minX -= activeDetectionRadius;
        maxX += activeDetectionRadius;
        minZ -= activeDetectionRadius;
        maxZ += activeDetectionRadius;

        // 6. Determinar os pontos da grelha que estão próximos da mancha e posicionar as setas
        int spawnCount = 0;
        List<GameObject> nextSpawned = new List<GameObject>();
        float sqrRadius = activeDetectionRadius * activeDetectionRadius;

        // Limitações de segurança para evitar loops infinitos ou extremamente pesados
        if (activeGridSpacing < 10.0f)
        {
            activeGridSpacing = 10.0f;
        }

        // Evitar processar áreas absurdas durante frames de transição ou desalinhamento inicial de coordenadas
        if (maxX - minX > 30000f || maxZ - minZ > 30000f)
        {
            Debug.LogWarning($"[SpillCurrentsGrid] Bounding box da mancha demasiado grande ({maxX - minX:F0}x{maxZ - minZ:F0}m). Ignorando grelha neste frame para evitar hang.");
            ClearGrid();
            return;
        }

        for (float x = minX; x <= maxX; x += activeGridSpacing)
        {
            for (float z = minZ; z <= maxZ; z += activeGridSpacing)
            {
                if (spawnCount >= maxArrowsLimit)
                {
                    break;
                }

                // Posicionar na altura de referência da primeira mancha + heightOffset
                Vector3 gridPoint = new Vector3(x, referenceY + heightOffset, z);
                
                // Verificar proximidade em relação a qualquer ponto do spill (2D)
                bool isClose = false;
                for (int i = 0; i < localPoints.Count; i++)
                {
                    float dx = gridPoint.x - localPoints[i].x;
                    float dz = gridPoint.z - localPoints[i].z;
                    if (dx * dx + dz * dz <= sqrRadius)
                    {
                        isClose = true;
                        break;
                    }
                }

                if (isClose)
                {
                    GameObject arrow = null;
                    while (arrowPool.Count > 0 && arrow == null)
                    {
                        arrow = arrowPool[arrowPool.Count - 1];
                        arrowPool.RemoveAt(arrowPool.Count - 1);
                    }
                    if (arrow == null)
                    {
                        arrow = Instantiate(arrowPrefab, container);
                        
                        // Remover todos os colididores da seta para não interferir com os raycasts (Hover, Medições, etc.)
                        Collider[] colliders = arrow.GetComponentsInChildren<Collider>(true);
                        foreach (var col in colliders)
                        {
                            Destroy(col);
                        }
                    }

                    // Ativar o GameObject
                    arrow.SetActive(true);

                    // 1. Remover o CesiumGlobeAnchor antigo para limpar coordenadas stale do prefab/pool
                    CesiumGlobeAnchor oldAnchor = arrow.GetComponent<CesiumGlobeAnchor>();
                    if (oldAnchor != null)
                    {
                        DestroyImmediate(oldAnchor);
                    }

                    // 2. Definir posição, rotação e escala no transform Unity
                    arrow.transform.position = gridPoint;
                    arrow.transform.localRotation = Quaternion.Euler(0f, yawAngle, 0f);
                    arrow.transform.localScale = activeArrowScale;

                    // 3. Adicionar o CesiumGlobeAnchor fresco (inicializa-se na posição do transform que acabamos de definir)
                    CesiumGlobeAnchor newAnchor = arrow.AddComponent<CesiumGlobeAnchor>();
                    newAnchor.detectTransformChanges = false; // desativar polling para performance

                    // Garantir que a cor do material está atualizada com o Inspector
                    if (overlayMaterial == null || overlayMaterial.color != arrowColor)
                    {
                        InitializeMaterial();
                    }

                    // Aplicar o material de overlay em todos os MeshRenderers
                    MeshRenderer[] arrowRenderers = arrow.GetComponentsInChildren<MeshRenderer>(true);
                    foreach (var r in arrowRenderers)
                    {
                        r.material = overlayMaterial;
                        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        r.receiveShadows = false;
                    }

                    nextSpawned.Add(arrow);
                    spawnCount++;
                }
            }
            if (spawnCount >= maxArrowsLimit)
            {
                break;
            }
        }

        // Recolher setas que sobraram
        foreach (var arrow in spawnedArrows)
        {
            if (!nextSpawned.Contains(arrow))
            {
                if (arrow != null)
                {
                    arrow.SetActive(false);
                    arrowPool.Add(arrow);
                }
            }
        }

        // Garantir que o contentor do pai se mantém com escala identity para que a escala individual
        // das setas controle perfeitamente o seu aspeto visual e as posições de georreferenciação não sofram offsets.
        container.localScale = Vector3.one;

        spawnedArrows = nextSpawned;
    }

    private Transform GetOrCreateContainer()
    {
        if (spillManager == null || spillManager.georeference == null) return null;

        // Parentar o container diretamente à raiz da Georreferenciação do Cesium.
        // Isto evita "nested globe anchors" (âncoras em objetos com pais que também têm âncoras/rotações),
        // o que causa desvios de precisão geográfica e faz com que as setas voem/desapareçam.
        Transform parentTransform = spillManager.georeference.transform;

        string containerName = "SpillCurrentsGrid_ArrowsContainer";
        Transform container = parentTransform.Find(containerName);
        if (container == null)
        {
            GameObject containerGo = new GameObject(containerName);
            container = containerGo.transform;
            container.SetParent(parentTransform, false);
            container.localPosition = Vector3.zero;
            container.localRotation = Quaternion.identity;
            container.localScale = Vector3.one;
        }
        else if (container.parent != parentTransform)
        {
            container.SetParent(parentTransform, false);
            container.localPosition = Vector3.zero;
            container.localRotation = Quaternion.identity;
            container.localScale = Vector3.one;
        }
        return container;
    }

    private Vector2 GetCentroidForStep(int index)
    {
        var spills = spillManager.loader.GetSpillsFromTimestamp(index);
        if (spills == null || spills.Count == 0) return Vector2.zero;

        double sumLat = 0;
        double sumLon = 0;
        int count = 0;
        foreach (var spill in spills)
        {
            foreach (var p in spill.points)
            {
                sumLat += p.x;
                sumLon += p.y;
                count++;
            }
        }
        if (count == 0) return Vector2.zero;
        return new Vector2((float)(sumLat / count), (float)(sumLon / count));
    }

    private Vector3 GetDriftDirection(int index)
    {
        int totalSteps = spillManager.loader.GetTotalSteps();
        if (totalSteps <= 1) return Vector3.forward;

        int nextIndex = index + 1;
        int prevIndex = index;
        if (nextIndex >= totalSteps)
        {
            nextIndex = index;
            prevIndex = index - 1;
        }

        Vector2 centroidPrev = GetCentroidForStep(prevIndex);
        Vector2 centroidNext = GetCentroidForStep(nextIndex);

        if (centroidPrev == Vector2.zero || centroidNext == Vector2.zero)
        {
            return Vector3.forward;
        }

        float height = (float)SpillManager.spillPlaneHeight;
        Vector3 localPrev = GetLocalPositionForCoordinate(centroidPrev, height);
        Vector3 localNext = GetLocalPositionForCoordinate(centroidNext, height);

        Vector3 direction = localNext - localPrev;
        direction.y = 0f;

        if (direction.sqrMagnitude < 0.0001f)
        {
            return Vector3.forward;
        }
        return direction.normalized;
    }

    private Vector3 GetLocalPositionForCoordinate(Vector2 latLon, float height)
    {
        if (spillManager.georeference == null) return Vector3.zero;
        double3 ecef = CesiumWgs84Ellipsoid.LongitudeLatitudeHeightToEarthCenteredEarthFixed(new double3(latLon.y, latLon.x, height));
        double3 localPosDouble = spillManager.georeference.TransformEarthCenteredEarthFixedPositionToUnity(ecef);
        return new Vector3((float)localPosDouble.x, (float)localPosDouble.y, (float)localPosDouble.z);
    }
}
