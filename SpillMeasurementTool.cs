using UnityEngine;
using CesiumForUnity;
using Unity.Mathematics;
using TMPro;

/// <summary>
/// Ferramenta de Medição Básica para o Digital Twin de Derrames de Óleo.
/// Permite ao utilizador clicar em dois pontos (A e B) na superfície do Cesium,
/// calcula a distância geográfica real em metros usando coordenadas ECEF
/// e desenha uma linha reta visível através de qualquer objeto (incluindo o óleo).
/// </summary>
[RequireComponent(typeof(LineRenderer))]
public class SpillMeasurementTool : MonoBehaviour
{
    [Header("Configuração Cesium")]
    [Tooltip("Referência ao componente CesiumGeoreference. Se nulo, procura na cena.")]
    public CesiumGeoreference georeference;

    [Header("Indicadores Visuais")]
    [Tooltip("Prefab do indicador visual (ex: esfera). Se nulo, o script cria uma esfera procedural.")]
    public GameObject pointPrefab;
    [Tooltip("Escala padrão da esfera visual criada proceduralmente.")]
    public float defaultPointScale = 15f;

    [Header("Configuração da Reta")]
    [Tooltip("Largura da linha que une os dois pontos de medição.")]
    public float lineWidth = 5f;
    [Tooltip("Cor da medição (pontos e reta).")]
    public Color measureColor = Color.cyan;

    [Header("Feedback de UI (Opcional)")]
    [Tooltip("Componente de texto do TextMeshPro para exibir a distância.")]
    public TextMeshProUGUI distanceText;

    [Header("Janela de Dados (Controlo de Medição)")]
    [Tooltip("Referência ao UIDragHandler da janela Data. A medição só funcionará se esta janela estiver aberta.")]
    public UIDragHandler dataWindowDragHandler;

    // Estado da medição
    private Vector3? pointAPositionUnity = null;
    private Vector3? pointBPositionUnity = null;

    private double3 pointAEcef;
    private double3 pointBEcef;

    private GameObject pointAObject = null;
    private GameObject pointBObject = null;

    private Camera mainCamera;
    private LineRenderer lineRenderer;
    private Material overlayMaterial;

    void Awake()
    {
        lineRenderer = GetComponent<LineRenderer>();
    }

    void Start()
    {
        // Tenta obter o CesiumGeoreference na cena caso não esteja mapeado
        if (georeference == null)
        {
            georeference = FindObjectOfType<CesiumGeoreference>();
        }
        
        mainCamera = Camera.main;

        // Fallback dinâmico para encontrar o UIDragHandler da janela Data se não associado no Inspector
        if (dataWindowDragHandler == null)
        {
            foreach (var dragHandler in FindObjectsOfType<UIDragHandler>(true)) // inclui inativos
            {
                if (dragHandler.gameObject.name.Contains("Data") || 
                    (dragHandler.windowToMove != null && dragHandler.windowToMove.gameObject.name.Contains("Data")))
                {
                    dataWindowDragHandler = dragHandler;
                    break;
                }
            }
        }

        // Tenta inicializar o Shader customizado de overlay
        SpillManager manager = FindObjectOfType<SpillManager>();
        Shader overlayShader = (manager != null && manager.overlayShader != null) ? manager.overlayShader : Shader.Find("Custom/OverlayShader");
        if (overlayShader != null)
        {
            overlayMaterial = new Material(overlayShader);
            overlayMaterial.color = measureColor;
        }
        else
        {
            Debug.LogWarning("SpillMeasurementTool: Shader 'Custom/OverlayShader' não encontrado! Usando material fallback standard.");
            overlayMaterial = new Material(Shader.Find("Sprites/Default"));
            overlayMaterial.color = measureColor;
        }

        // Configuração inicial do LineRenderer
        lineRenderer.positionCount = 0;
        lineRenderer.startWidth = lineWidth;
        lineRenderer.endWidth = lineWidth;
        lineRenderer.widthMultiplier = 1.0f;
        lineRenderer.startColor = measureColor;
        lineRenderer.endColor = measureColor;
        lineRenderer.material = overlayMaterial;
        lineRenderer.useWorldSpace = true;
        lineRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lineRenderer.receiveShadows = false;
        lineRenderer.enabled = false; // Desativado até haver uma medição completa

        if (distanceText != null)
        {
            distanceText.text = "Selecione Ponto A";
        }
    }

    void Update()
    {
        // Apenas permite a medição se a janela Data estiver visível/aberta.
        // Se a janela estiver fechada, limpa automaticamente qualquer reta ou marcadores pendentes.
        if (dataWindowDragHandler == null || !dataWindowDragHandler.IsOpen)
        {
            ResetMeasurement();
            return;
        }

        // Deteta clique do botão esquerdo do rato para definir pontos
        if (Input.GetMouseButtonDown(0))
        {
            // Ignora o clique se estiver sobre um elemento de UI
            if (UnityEngine.EventSystems.EventSystem.current != null &&
                UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject())
            {
                return;
            }

            PerformRaycast();
        }

        // Deteta clique do botão direito do rato para limpar a medição
        if (Input.GetMouseButtonDown(1))
        {
            // Ignora o clique se estiver sobre um elemento de UI
            if (UnityEngine.EventSystems.EventSystem.current != null &&
                UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject())
            {
                return;
            }

            ResetMeasurement();
        }

        // IMPORTANTE: Atualiza as posições da linha a cada frame.
        // Como os GameObjects dos pontos A e B têm CesiumGlobeAnchor, o Cesium ajusta as suas posições Unity
        // automaticamente quando a origem georreferenciada é alterada (shifting origin).
        // Ao redefinir as posições da linha no Update, garantimos que a reta acompanha perfeitamente os marcadores.
        UpdateLineRendererPositions();
    }

    /// <summary>
    /// Mantém as posições do LineRenderer em sincronia com os GameObjects dos pontos de medição.
    /// </summary>
    private void UpdateLineRendererPositions()
    {
        if (pointAObject != null && pointBObject != null)
        {
            if (!lineRenderer.enabled) lineRenderer.enabled = true;
            lineRenderer.positionCount = 2;
            lineRenderer.SetPosition(0, pointAObject.transform.position);
            lineRenderer.SetPosition(1, pointBObject.transform.position);
        }
        else
        {
            lineRenderer.positionCount = 0;
            if (lineRenderer.enabled) lineRenderer.enabled = false;
        }
    }

    /// <summary>
    /// Dispara um Raycast a partir da posição do rato no ecrã para detetar a colisão com o relevo ou água.
    /// </summary>
    private void PerformRaycast()
    {
        if (mainCamera == null)
        {
            mainCamera = Camera.main;
            if (mainCamera == null) return;
        }

        if (georeference == null)
        {
            georeference = FindObjectOfType<CesiumGeoreference>();
        }

        // Calcular a altura local do plano da água considerando o Origin Shift do Cesium
        double waterY = 0.0;
        if (georeference != null)
        {
            waterY = SpillManager.spillPlaneHeight - georeference.height;
        }

        // Criar o plano horizontal na altura local correta da água
        Plane waterPlane = new Plane(Vector3.up, new Vector3(0f, (float)waterY, 0f));
        Ray ray = mainCamera.ScreenPointToRay(Input.mousePosition);

        if (waterPlane.Raycast(ray, out float enterDistance))
        {
            Vector3 hitPoint = ray.GetPoint(enterDistance);
            ProcessClick(hitPoint);
        }
    }

    /// <summary>
    /// Processa o ponto de impacto detetado pelo Raycast, alternando o ciclo A -> B -> Reset.
    /// </summary>
    private void ProcessClick(Vector3 hitPoint)
    {
        if (georeference == null)
        {
            Debug.LogError("SpillMeasurementTool: CesiumGeoreference não atribuído e não encontrado na cena!");
            return;
        }

        // Converte a coordenada Unity 3D local do impacto para ECEF
        double3 hitPointEcef = georeference.TransformUnityPositionToEarthCenteredEarthFixed(new double3(hitPoint.x, hitPoint.y, hitPoint.z));

        // Caso 1: Novo ciclo de medição (primeiro clique ou após uma medição completa)
        if (pointAPositionUnity == null || (pointAPositionUnity != null && pointBPositionUnity != null))
        {
            ResetMeasurement();

            pointAPositionUnity = hitPoint;
            pointAEcef = hitPointEcef;

            // Instancia/cria o indicador visual para o Ponto A
            pointAObject = SpawnIndicator(hitPoint, "Measurement_Point_A", pointAEcef);
            
            if (distanceText != null)
            {
                distanceText.text = "Selecione Ponto B";
            }
        }
        // Caso 2: Ponto A já existe e estamos a colocar o Ponto B (fecho da medição)
        else if (pointAPositionUnity != null && pointBPositionUnity == null)
        {
            pointBPositionUnity = hitPoint;
            pointBEcef = hitPointEcef;

            // Instancia/cria o indicador visual para o Ponto B
            pointBObject = SpawnIndicator(hitPoint, "Measurement_Point_B", pointBEcef);

            // Calcula a distância real tridimensional (em metros) no espaço ECEF
            double distanceInMeters = math.distance(pointAEcef, pointBEcef);
            double distanceInKm = distanceInMeters / 1000.0;

            if (distanceText != null)
            {
                distanceText.text = $"{distanceInKm:F2} km";
            }
        }
    }

    /// <summary>
    /// Instancia o prefab indicado ou cria uma esfera primitiva caso não exista prefab,
    /// aplicando o material de overlay (ZTest Always) para visibilidade através de qualquer objeto.
    /// </summary>
    private GameObject SpawnIndicator(Vector3 unityPosition, string name, double3 ecefPosition)
    {
        GameObject indicator;
        
        if (pointPrefab != null)
        {
            indicator = Instantiate(pointPrefab, unityPosition, Quaternion.identity);
            
            // Força o material de overlay no prefab instanciado para garantir que também é visto através dos objetos
            Renderer[] renderers = indicator.GetComponentsInChildren<Renderer>();
            foreach (var r in renderers)
            {
                r.material = overlayMaterial;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
        }
        else
        {
            // Criação procedural se não for fornecido prefab
            indicator = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            indicator.transform.position = unityPosition;
            indicator.transform.localScale = Vector3.one * defaultPointScale;
            
            Renderer rend = indicator.GetComponent<Renderer>();
            if (rend != null)
            {
                rend.material = overlayMaterial;
                rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                rend.receiveShadows = false;
            }

            // Remove o colisor para evitar que o utilizador clique no próprio ponto na próxima medição
            Collider col = indicator.GetComponent<Collider>();
            if (col != null)
            {
                Destroy(col);
            }
        }

        indicator.name = name;

        // Define a georeferência como pai para boa organização na hierarquia
        if (georeference != null)
        {
            indicator.transform.SetParent(georeference.transform, true);
        }

        // Anexa um CesiumGlobeAnchor para manter a estabilidade geográfica mesmo que o centro da cena mude
        CesiumGlobeAnchor anchor = indicator.GetComponent<CesiumGlobeAnchor>();
        if (anchor == null)
        {
            anchor = indicator.AddComponent<CesiumGlobeAnchor>();
        }

        // Converte ECEF para Longitude/Latitude/Altitude e atribui à âncora
        double3 lonLatHeight = CesiumWgs84Ellipsoid.EarthCenteredEarthFixedToLongitudeLatitudeHeight(ecefPosition);
        anchor.longitudeLatitudeHeight = lonLatHeight;

        return indicator;
    }

    /// <summary>
    /// Limpa os marcadores visuais e reseta as variáveis de estado.
    /// </summary>
    public void ResetMeasurement()
    {
        pointAPositionUnity = null;
        pointBPositionUnity = null;

        if (pointAObject != null)
        {
            Destroy(pointAObject);
            pointAObject = null;
        }

        if (pointBObject != null)
        {
            Destroy(pointBObject);
            pointBObject = null;
        }

        if (lineRenderer != null)
        {
            lineRenderer.positionCount = 0;
            lineRenderer.enabled = false;
        }

        if (distanceText != null)
        {
            distanceText.text = "Selecione Ponto A";
        }
    }

    private void OnDisable()
    {
        ResetMeasurement();
    }

    private void OnDestroy()
    {
        ResetMeasurement();
    }
}

