using UnityEngine;
using System.Collections.Generic;
using CesiumForUnity;
using Unity.Mathematics;
using TMPro;

[RequireComponent(typeof(LineRenderer))]
public class SpillSensitiveZoneTool : MonoBehaviour
{
    [Header("Configuração UI (Reaproveitado)")]
    public GameObject namingWindow;
    public TMP_InputField namingInputField;

    [Header("UI de Ajuda")]
    [Tooltip("Texto de apoio exibido no Canvas quando o modo de desenho está ativo.")]
    public TextMeshProUGUI drawHelpText;

    [Header("Ajustes Visuais das Zonas")]
    public Color pointColor = new Color(1f, 0.5f, 0f, 1f); // Laranja
    public Color lineColor = Color.red;
    public Color fillColor = new Color(1f, 0f, 0f, 0.4f); // Vermelho semitransparente
    public float pointSize = 15f;
    public float lineWidth = 5f;

    [Header("Ajustes de Escala da Etiqueta")]
    [Tooltip("Multiplicador de escala da etiqueta de texto consoante a distância.")]
    public float labelScaleMultiplier = 0.05f;
    [Tooltip("Escala mínima da etiqueta de texto.")]
    public float labelMinScale = 1.0f;
    [Tooltip("Escala máxima da etiqueta de texto.")]
    public float labelMaxScale = 250.0f;

    [Header("Referências")]
    public CesiumGeoreference georeference;
    public Camera mainCamera;

    private bool isDrawingZone = false;
    public bool IsDrawingZone => isDrawingZone;
    private List<GameObject> tempVertexMarkers = new List<GameObject>();
    private LineRenderer tempLineRenderer;
    private GameObject currentZoneToName = null;

    private List<GameObject> permanentZones = new List<GameObject>();
    private bool showSensitiveZones = true;
    public bool ShowSensitiveZones => showSensitiveZones;

    public void SetShowSensitiveZones(bool show)
    {
        showSensitiveZones = show;
        foreach (var zone in permanentZones)
        {
            if (zone != null)
            {
                zone.SetActive(showSensitiveZones);
            }
        }
    }

    private Shader GetOverlayShader()
    {
        SpillManager manager = FindObjectOfType<SpillManager>();
        return (manager != null && manager.overlayShader != null) ? manager.overlayShader : Shader.Find("Custom/OverlayShader");
    }

    void Awake()
    {
        tempLineRenderer = GetComponent<LineRenderer>();
    }

    void Start()
    {
        if (georeference == null) georeference = FindObjectOfType<CesiumGeoreference>();
        if (mainCamera == null) mainCamera = Camera.main;

        // Configuração inicial do LineRenderer temporário
        tempLineRenderer.positionCount = 0;
        tempLineRenderer.startWidth = lineWidth;
        tempLineRenderer.endWidth = lineWidth;
        tempLineRenderer.useWorldSpace = true;

        Shader overlayShader = GetOverlayShader();
        if (overlayShader != null)
        {
            tempLineRenderer.material = new Material(overlayShader) { color = lineColor };
        }
        else
        {
            tempLineRenderer.material = new Material(Shader.Find("Sprites/Default")) { color = lineColor };
        }

        // Esconder o texto de ajuda no arranque
        if (drawHelpText != null)
        {
            drawHelpText.gameObject.SetActive(false);
        }
    }

    void Update()
    {
        // Se premir H e não estiver a escrever num input field, ativa o modo de desenho
        if (Input.GetKeyDown(KeyCode.H) && !IsInputFieldFocused())
        {
            StartDrawingZone();
        }

        if (!isDrawingZone || mainCamera == null || georeference == null) return;

        // Se a janela de nomenclatura estiver aberta, ignorar cliques
        if (namingWindow != null && namingWindow.activeSelf) return;

        // Desenhar a linha a acompanhar a posição das setas 3D temporárias
        UpdateTempLine();

        if (Input.GetMouseButtonDown(0))
        {
            // Evitar criar pontos ao clicar em janelas de UI
            if (UnityEngine.EventSystems.EventSystem.current != null && 
                UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject())
            {
                return;
            }

            PlaceVertex();
        }
    }

    public void StartDrawingZone()
    {
        // Cancelar desenho anterior se já estivesse em progresso
        CancelDrawing();

        // 1. Garantir que a janela de medições (Data) está fechada
        foreach (var dragHandler in FindObjectsOfType<UIDragHandler>(true))
        {
            string name = dragHandler.gameObject.name.ToLower();
            string targetName = dragHandler.windowToMove != null ? dragHandler.windowToMove.gameObject.name.ToLower() : "";
            if (name.Contains("data") || targetName.Contains("data"))
            {
                dragHandler.CloseWindow();
                break;
            }
        }

        // 2. Ativar texto de apoio no Canvas
        if (drawHelpText != null)
        {
            drawHelpText.text = "Clique no mar para colocar vértices. Pressione Shift + Clique no último ponto para fechar a zona.";
            drawHelpText.gameObject.SetActive(true);
        }

        isDrawingZone = true;
        Debug.Log("[SpillSensitiveZoneTool] Modo de desenho de zona sensível ATIVADO. Clique para definir vértices. Shift+Clique no último para fechar.");
    }

    private void PlaceVertex()
    {
        double waterY = SpillManager.spillPlaneHeight - georeference.height;
        Plane waterPlane = new Plane(Vector3.up, new Vector3(0f, (float)waterY, 0f));
        Ray ray = mainCamera.ScreenPointToRay(Input.mousePosition);

        if (waterPlane.Raycast(ray, out float enterDistance))
        {
            Vector3 hitPoint = ray.GetPoint(enterDistance);
            bool isClosing = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

            // Criar a representação do ponto
            GameObject ptGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ptGo.name = $"TempVertex_{tempVertexMarkers.Count}";
            ptGo.transform.SetParent(georeference.transform, false);
            ptGo.transform.position = hitPoint;
            ptGo.transform.localScale = Vector3.one * pointSize;
            Destroy(ptGo.GetComponent<Collider>());

            Shader overlayShader = GetOverlayShader();
            Material ptMat = (overlayShader != null) ? new Material(overlayShader) : new Material(Shader.Find("Sprites/Default"));
            ptMat.color = pointColor;
            ptGo.GetComponent<Renderer>().material = ptMat;

            // Adicionar âncora para estabilidade geográfica
            ptGo.AddComponent<CesiumGlobeAnchor>();
            tempVertexMarkers.Add(ptGo);

            if (isClosing)
            {
                if (tempVertexMarkers.Count >= 3)
                {
                    CloseAndCreateZone();
                }
                else
                {
                    Debug.LogWarning("[SpillSensitiveZoneTool] São necessários pelo menos 3 pontos para criar uma zona!");
                }
            }
        }
    }

    private void CloseAndCreateZone()
    {
        // Desativar texto de apoio
        if (drawHelpText != null)
        {
            drawHelpText.gameObject.SetActive(false);
        }

        // 1. Criar o GameObject definitivo da zona
        GameObject zoneGo = new GameObject($"SensitiveZone_{System.Guid.NewGuid().ToString().Substring(0, 5)}");
        zoneGo.transform.SetParent(georeference.transform, false);
        zoneGo.SetActive(showSensitiveZones);
        permanentZones.Add(zoneGo);

        // Centróide (média das posições dos vértices temporários)
        double avgLat = 0, avgLon = 0;
        List<Vector3> worldPoints = new List<Vector3>();
        foreach (var marker in tempVertexMarkers)
        {
            CesiumGlobeAnchor anchor = marker.GetComponent<CesiumGlobeAnchor>();
            avgLon += anchor.longitudeLatitudeHeight.x;
            avgLat += anchor.longitudeLatitudeHeight.y;
            worldPoints.Add(marker.transform.position);
        }
        avgLat /= tempVertexMarkers.Count;
        avgLon /= tempVertexMarkers.Count;
        double zoneHeight = SpillManager.spillPlaneHeight + 0.15; // 15cm acima do mar

        // Georreferenciar o root da zona
        CesiumGlobeAnchor zoneAnchor = zoneGo.AddComponent<CesiumGlobeAnchor>();
        zoneAnchor.longitudeLatitudeHeight = new double3(avgLon, avgLat, zoneHeight);

        // Converter pontos do mundo para o espaço local da zona
        List<Vector3> localPoints = new List<Vector3>();
        foreach (var wp in worldPoints)
        {
            localPoints.Add(zoneGo.transform.InverseTransformPoint(wp));
        }

        Shader overlayShader = GetOverlayShader();

        // 2. Criar a Mesh de Preenchimento (Procedural Fan)
        GameObject meshGo = new GameObject("VisualMesh");
        meshGo.transform.SetParent(zoneGo.transform, false);
        MeshFilter mf = meshGo.AddComponent<MeshFilter>();
        MeshRenderer mr = meshGo.AddComponent<MeshRenderer>();
        Mesh polygonMesh = CreatePolygonMesh(localPoints);
        mf.mesh = polygonMesh;
        mr.material = (overlayShader != null) ? new Material(overlayShader) { color = fillColor } : new Material(Shader.Find("Sprites/Default")) { color = fillColor };
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;

        // Adicionar MeshCollider e componente de informação de área para Deteção de Hover
        MeshCollider col = meshGo.AddComponent<MeshCollider>();
        col.sharedMesh = polygonMesh;

        SpillSensitiveZone zoneComp = meshGo.AddComponent<SpillSensitiveZone>();
        zoneComp.areaM2 = CalculateArea(localPoints);
        zoneComp.zoneName = "zona protegida";

        // 3. Criar o Contorno Fechado (LineRenderer)
        GameObject linesGo = new GameObject("BoundaryLines");
        linesGo.transform.SetParent(zoneGo.transform, false);
        LineRenderer lr = linesGo.AddComponent<LineRenderer>();
        lr.useWorldSpace = false;
        lr.startWidth = lineWidth;
        lr.endWidth = lineWidth;
        lr.material = (overlayShader != null) ? new Material(overlayShader) { color = lineColor } : new Material(Shader.Find("Sprites/Default")) { color = lineColor };
        
        Vector3[] linePoints = new Vector3[localPoints.Count + 1];
        for (int i = 0; i < localPoints.Count; i++) linePoints[i] = localPoints[i];
        linePoints[localPoints.Count] = localPoints[0]; // Fecha o loop
        lr.positionCount = linePoints.Length;
        lr.SetPositions(linePoints);

        // 4. Criar as Esferas de Vértice definitivas
        for (int i = 0; i < localPoints.Count; i++)
        {
            GameObject vSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            vSphere.name = $"Vertex_{i}";
            vSphere.transform.SetParent(zoneGo.transform, false);
            vSphere.transform.localPosition = localPoints[i];
            vSphere.transform.localScale = Vector3.one * pointSize;
            Destroy(vSphere.GetComponent<Collider>());
            vSphere.GetComponent<Renderer>().material = (overlayShader != null) ? new Material(overlayShader) { color = pointColor } : new Material(Shader.Find("Sprites/Default")) { color = pointColor };
        }

        // 5. Criar Etiqueta de NomeTMP flutuante
        GameObject labelGo = new GameObject("HoverName");
        labelGo.transform.SetParent(zoneGo.transform, false);
        labelGo.transform.localPosition = new Vector3(0f, 15f, 0f); // 15m acima do centróide
        TextMeshPro tmp = labelGo.AddComponent<TextMeshPro>();
        tmp.text = "zona protegida";
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.fontSize = 24;
        tmp.color = Color.white;
        tmp.outlineWidth = 0.2f;
        tmp.outlineColor = new Color32(0, 0, 0, 255);

        Material tmpMat = tmp.fontMaterial;
        Shader tmpOverlayShader = Shader.Find("TextMeshPro/Distance Field Overlay");
        if (tmpOverlayShader != null) tmpMat.shader = tmpOverlayShader;
        else tmpMat.SetInt("_ZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
        tmpMat.renderQueue = 4200;

        labelGo.AddComponent<FaceCamera>();

        // Adicionar script de redimensionamento dinâmico ao texto
        MarkerScaler scaler = labelGo.AddComponent<MarkerScaler>();
        scaler.scaleMultiplier = labelScaleMultiplier;
        scaler.minScale = labelMinScale;
        scaler.maxScale = labelMaxScale;

        // 6. Configurar UI de Nomenclatura
        currentZoneToName = zoneGo;
        isDrawingZone = false;
        ClearTempMarkers();

        if (namingWindow != null && namingInputField != null)
        {
            namingWindow.SetActive(true);
            namingInputField.text = "";
            namingInputField.ActivateInputField();

            LockCamaraLeo camLock = FindObjectOfType<LockCamaraLeo>();
            if (camLock != null) camLock.UnlockCursor();
        }
    }

    public void ConfirmZoneName()
    {
        if (currentZoneToName != null && namingInputField != null)
        {
            string zoneName = namingInputField.text;
            if (!string.IsNullOrWhiteSpace(zoneName))
            {
                Transform labelTrans = currentZoneToName.transform.Find("HoverName");
                if (labelTrans != null)
                {
                    TextMeshPro tmp = labelTrans.GetComponent<TextMeshPro>();
                    if (tmp != null) tmp.text = zoneName;
                }

                // Atualizar o nome no componente de hover
                Transform meshTrans = currentZoneToName.transform.Find("VisualMesh");
                if (meshTrans != null)
                {
                    SpillSensitiveZone zoneComp = meshTrans.GetComponent<SpillSensitiveZone>();
                    if (zoneComp != null) zoneComp.zoneName = zoneName;
                }
            }
            currentZoneToName = null;
        }

        if (namingWindow != null) namingWindow.SetActive(false);

        LockCamaraLeo camLock = FindObjectOfType<LockCamaraLeo>();
        if (camLock != null) camLock.LockCursor();
    }

    public void CancelZoneName()
    {
        if (currentZoneToName != null)
        {
            permanentZones.Remove(currentZoneToName);
            DestroyZoneObjects(currentZoneToName);
            currentZoneToName = null;
        }

        if (namingWindow != null) namingWindow.SetActive(false);

        LockCamaraLeo camLock = FindObjectOfType<LockCamaraLeo>();
        if (camLock != null) camLock.LockCursor();
    }

    private Mesh CreatePolygonMesh(List<Vector3> vertices)
    {
        Mesh mesh = new Mesh();
        mesh.vertices = vertices.ToArray();

        int[] triangles = new int[(vertices.Count - 2) * 3 * 2];
        for (int i = 0; i < vertices.Count - 2; i++)
        {
            triangles[i * 6] = 0;
            triangles[i * 6 + 1] = i + 1;
            triangles[i * 6 + 2] = i + 2;

            triangles[i * 6 + 3] = 0;
            triangles[i * 6 + 4] = i + 2;
            triangles[i * 6 + 5] = i + 1;
        }
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private float CalculateArea(List<Vector3> vertices)
    {
        if (vertices == null || vertices.Count < 3) return 0f;

        double area = 0;
        int n = vertices.Count;
        for (int i = 0; i < n; i++)
        {
            Vector3 current = vertices[i];
            Vector3 next = vertices[(i + 1) % n];
            area += (double)current.x * next.z - (double)next.x * current.z;
        }

        return (float)(System.Math.Abs(area) * 0.5f);
    }

    private void UpdateTempLine()
    {
        if (tempVertexMarkers.Count < 2 || tempLineRenderer == null)
        {
            if (tempLineRenderer != null) tempLineRenderer.positionCount = 0;
            return;
        }

        tempLineRenderer.positionCount = tempVertexMarkers.Count;
        for (int i = 0; i < tempVertexMarkers.Count; i++)
        {
            if (tempVertexMarkers[i] != null)
            {
                tempLineRenderer.SetPosition(i, tempVertexMarkers[i].transform.position);
            }
        }
    }

    private void ClearTempMarkers()
    {
        foreach (var marker in tempVertexMarkers) if (marker != null) Destroy(marker);
        tempVertexMarkers.Clear();
        if (tempLineRenderer != null) tempLineRenderer.positionCount = 0;
    }

    private void CancelDrawing()
    {
        isDrawingZone = false;
        ClearTempMarkers();
        if (drawHelpText != null)
        {
            drawHelpText.gameObject.SetActive(false);
        }
    }

    private void DestroyZoneObjects(GameObject zone)
    {
        if (zone == null) return;
        
        // Limpar material da visual mesh
        Transform meshTrans = zone.transform.Find("VisualMesh");
        if (meshTrans != null)
        {
            MeshRenderer mr = meshTrans.GetComponent<MeshRenderer>();
            if (mr != null && mr.material != null) Destroy(mr.material);
        }

        // Limpar material do contorno
        Transform linesTrans = zone.transform.Find("BoundaryLines");
        if (linesTrans != null)
        {
            LineRenderer lr = linesTrans.GetComponent<LineRenderer>();
            if (lr != null && lr.material != null) Destroy(lr.material);
        }

        // Limpar material das esferas dos vértices
        Renderer[] renderers = zone.GetComponentsInChildren<Renderer>(true);
        foreach (var r in renderers)
        {
            if (r != null && r.gameObject != meshTrans.gameObject)
            {
                if (r.material != null) Destroy(r.material);
            }
        }

        Destroy(zone);
    }

    public void ClearAllSensitiveZones()
    {
        if (namingWindow != null) namingWindow.SetActive(false);
        currentZoneToName = null;
        CancelDrawing();

        foreach (var zone in permanentZones)
        {
            DestroyZoneObjects(zone);
        }
        permanentZones.Clear();
        Debug.Log("[SpillSensitiveZoneTool] Todas as zonas sensíveis foram removidas.");
    }

    private bool IsInputFieldFocused()
    {
        if (UnityEngine.EventSystems.EventSystem.current == null) return false;
        GameObject selected = UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject;
        if (selected == null) return false;
        
        return selected.GetComponent<TMPro.TMP_InputField>() != null || selected.GetComponent<UnityEngine.UI.InputField>() != null;
    }
}

public class SpillSensitiveZone : MonoBehaviour
{
    public string zoneName;
    public float areaM2;

    public float GetCurrentArea()
    {
        return areaM2;
    }
}
