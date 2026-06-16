using UnityEngine;
using UnityEngine.EventSystems;
using CesiumForUnity;
using TMPro;

/// <summary>
/// Ferramenta de Anotações/Markers para o Digital Twin de Derrames de Óleo.
/// Permite colocar marcadores georreferenciados no terreno/mar que acompanham a origem dinâmica do Cesium.
/// </summary>
public class SpillMarkerTool : MonoBehaviour
{
    [Header("Configurações da Ferramenta")]
    [Tooltip("Se ativado, pressionar 'F' irá criar novos marcadores.")]
    public bool isMarkerModeActive = false;

    [Tooltip("LayerMask para garantir que o Raycast atinge apenas a superfície (terreno/mar).")]
    public LayerMask surfaceLayerMask = Physics.DefaultRaycastLayers;

    [Tooltip("Câmara principal utilizada para o Raycast.")]
    public Camera mainCamera;

    [Tooltip("Referência ao CesiumGeoreference. Se vazio, o script tenta encontrar automaticamente.")]
    public CesiumGeoreference cesiumGeoreference;

    [Header("UI de Nomenclatura (Opcional)")]
    [Tooltip("A janela UI para dar nome à bandeira.")]
    public GameObject namingWindow;
    [Tooltip("O Input Field onde se escreve o nome.")]
    public TMP_InputField namingInputField;

    [Header("Ajustes de Escala da Bandeira")]
    [Tooltip("Multiplicador de quanto cresce a bandeira com a distância.")]
    public float flagScaleMultiplier = 0.05f;
    [Tooltip("Tamanho mínimo da bandeira.")]
    public float flagMinScale = 1.0f;
    [Tooltip("Tamanho máximo da bandeira.")]
    public float flagMaxScale = 250.0f;

    private GameObject currentMarkerToName = null;

    private void Start()
    {
        // Tentar obter a câmara principal se não estiver atribuída
        if (mainCamera == null)
        {
            mainCamera = Camera.main;
            if (mainCamera == null)
            {
                Debug.LogError("[SpillMarkerTool] Main Camera não encontrada. Por favor, atribua a câmara no Inspector.");
            }
        }

        // Tentar obter o CesiumGeoreference
        if (cesiumGeoreference == null)
        {
            cesiumGeoreference = FindObjectOfType<CesiumGeoreference>();
            if (cesiumGeoreference == null)
            {
                Debug.LogError("[SpillMarkerTool] CesiumGeoreference não encontrado! Os marcadores não conseguirão ler as coordenadas geográficas.");
            }
        }
    }

    private void Update()
    {
        // Se a janela de dar nome estiver aberta, ignorar os cliques para não criar bandeiras infinitas
        if (namingWindow != null && namingWindow.activeSelf)
            return;

        // Se o modo não está ativo, não fazer nada
        if (!isMarkerModeActive || mainCamera == null)
            return;

        // Se o utilizador estiver a escrever num campo de texto, ignorar atalhos
        if (IsInputFieldFocused())
            return;

        // Verificar se a tecla F foi premida
        if (Input.GetKeyDown(KeyCode.F))
        {
            // Ignorar se o cursor estiver sobre um elemento da Interface de Utilizador (UI)
            // Isto previne a criação de marcadores enquanto interage com janelas ou botões
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            {
                return;
            }

            PlaceMarker();
        }
    }

    /// <summary>
    /// Executa o Raycast e coloca o marcador no local do impacto.
    /// </summary>
    private void PlaceMarker()
    {
        if (cesiumGeoreference == null)
        {
            cesiumGeoreference = FindObjectOfType<CesiumGeoreference>();
        }

        // Calcular a altura local do plano da água considerando o Origin Shift do Cesium
        double waterY = 0.0;
        if (cesiumGeoreference != null)
        {
            waterY = SpillManager.spillPlaneHeight - cesiumGeoreference.height;
        }

        // Criar o plano horizontal na altura local correta da água
        Plane waterPlane = new Plane(Vector3.up, new Vector3(0f, (float)waterY, 0f));
        Ray ray = mainCamera.ScreenPointToRay(Input.mousePosition);

        if (waterPlane.Raycast(ray, out float enterDistance))
        {
            Vector3 hitPoint = ray.GetPoint(enterDistance);

            // Criar a bandeira dinamicamente via código no ponto exato do plano
            GameObject newMarker = CreateFlagObject(hitPoint);

            // === REGRA CRÍTICA DO CESIUM ===
            // Adicionar o CesiumGlobeAnchor para que o marcador fique fixo na Terra.
            // O componente irá automaticamente capturar as coordenadas da posição onde foi
            // instanciado e converter para Latitude/Longitude.
            CesiumGlobeAnchor anchor = newMarker.GetComponent<CesiumGlobeAnchor>();
            if (anchor == null)
            {
                anchor = newMarker.AddComponent<CesiumGlobeAnchor>();
            }

            // Ler as coordenadas geográficas diretamente do Globe Anchor recém-adicionado
            double longitude = anchor.longitudeLatitudeHeight.x;
            double latitude = anchor.longitudeLatitudeHeight.y;
            double height = anchor.longitudeLatitudeHeight.z;

            // Log para confirmação
            Debug.Log($"[SpillMarkerTool] Nova bandeira adicionada no plano! Lat: {latitude:F6}, Lon: {longitude:F6}, Altura: {height:F2}m.");
            
            // Iniciar o processo de nomenclatura da bandeira
            currentMarkerToName = newMarker;

            if (namingWindow != null && namingInputField != null)
            {
                namingWindow.SetActive(true);
                namingInputField.text = "";
                namingInputField.ActivateInputField();

                // Liberta o rato e congela a câmara para o utilizador poder escrever
                LockCamaraLeo camLock = FindObjectOfType<LockCamaraLeo>();
                if (camLock != null)
                {
                    camLock.UnlockCursor();
                }
            }
        }
    }

    /// <summary>
    /// Cria um marcador em formato de bandeira 3D usando primitivos do Unity.
    /// </summary>
    private GameObject CreateFlagObject(Vector3 position)
    {
        // 1. Root Object (Apenas para o CesiumGlobeAnchor e Posicionamento)
        GameObject flagRoot = new GameObject($"SpillMarker_Flag_{System.Guid.NewGuid().ToString().Substring(0, 5)}");
        
        // A REGRA DE OURO DO CESIUM:
        // O objeto deve ser filho do CesiumGeoreference ANTES de adicionar o CesiumGlobeAnchor
        // Isto resolve o aviso de "not nested inside a game object with a CesiumGeoreference" e o problema das coords a (0,0,0)
        if (cesiumGeoreference != null)
        {
            flagRoot.transform.SetParent(cesiumGeoreference.transform, true);
        }
        
        flagRoot.transform.position = position;

        // 1.5. Container visual (Para escalar de forma segura sem interferir com o CesiumGlobeAnchor)
        GameObject visualsRoot = new GameObject("Visuals");
        visualsRoot.transform.SetParent(flagRoot.transform, false);
        
        // Adicionar o script que escala o objeto dinamicamente consoante a distância à câmara
        MarkerScaler scaler = visualsRoot.AddComponent<MarkerScaler>();
        scaler.scaleMultiplier = flagScaleMultiplier;
        scaler.minScale = flagMinScale;
        scaler.maxScale = flagMaxScale;

        // Obter shader de overlay (ZTest Always)
        SpillManager manager = FindObjectOfType<SpillManager>();
        Shader overlayShader = (manager != null && manager.overlayShader != null) ? manager.overlayShader : Shader.Find("Custom/OverlayShader");

        // 2. Criar o mastro (Pole)
        GameObject pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pole.transform.SetParent(visualsRoot.transform, false);
        // O cilindro padrão tem 2m de altura. Escala Y = 2 -> 4m de altura.
        // Posição local Y = 2 coloca a base exatamente no Root (Y=0).
        pole.transform.localPosition = new Vector3(0, 2f, 0); 
        pole.transform.localScale = new Vector3(0.2f, 2f, 0.2f); 
        
        // Material do mastro (Cinzento de Overlay)
        Renderer poleRenderer = pole.GetComponent<Renderer>();
        if (poleRenderer != null)
        {
            Material poleMat = (overlayShader != null) ? new Material(overlayShader) : new Material(Shader.Find("Sprites/Default"));
            poleMat.color = Color.gray;
            poleRenderer.material = poleMat;
            poleRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            poleRenderer.receiveShadows = false;
        }
        Destroy(pole.GetComponent<Collider>()); // Evita bloquear futuros raycasts

        // 3. Criar a bandeira (pano)
        GameObject cloth = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cloth.transform.SetParent(visualsRoot.transform, false);
        // Colocar o pano no topo do mastro
        cloth.transform.localPosition = new Vector3(0.75f, 3.5f, 0); 
        cloth.transform.localScale = new Vector3(1.5f, 1f, 0.1f);
        
        // Material da bandeira (Cor Aleatória de Overlay)
        Renderer clothRenderer = cloth.GetComponent<Renderer>();
        if (clothRenderer != null)
        {
            Material clothMat = (overlayShader != null) ? new Material(overlayShader) : new Material(Shader.Find("Sprites/Default"));
            // Random.ColorHSV gera uma cor aleatória. Parâmetros forçam alta saturação e brilho.
            clothMat.color = UnityEngine.Random.ColorHSV(0f, 1f, 0.7f, 1f, 0.8f, 1f);
            clothRenderer.material = clothMat;
            clothRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            clothRenderer.receiveShadows = false;
        }
        Destroy(cloth.GetComponent<Collider>());

        // 4. Texto flutuante (Hover Name)
        GameObject textObj = new GameObject("HoverName");
        textObj.transform.SetParent(visualsRoot.transform, false);
        textObj.transform.localPosition = new Vector3(0, 7.0f, 0); // Acima do mastro (aumentado para acomodar texto maior)
        
        TextMeshPro tmp = textObj.AddComponent<TextMeshPro>();
        int unnamedCount = GetUnnamedMarkerCount();
        tmp.text = $"marker {unnamedCount + 1}";
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.fontSize = 24; // Aumentado de 12 para 24
        // Contorno para ser visível contra o céu ou água clara
        tmp.color = Color.white;
        tmp.outlineWidth = 0.2f;
        tmp.outlineColor = new Color32(0, 0, 0, 255);
        
        // Garantir que o texto aparece por cima de qualquer objeto (manchas, terreno, etc)
        Material tmpMat = tmp.fontMaterial; // Aceder ao fontMaterial clona a instância
        Shader tmpOverlayShader = Shader.Find("TextMeshPro/Distance Field Overlay");
        if (tmpOverlayShader != null)
        {
            tmpMat.shader = tmpOverlayShader;
        }
        else
        {
            // Fallback forçando ZTest Always
            tmpMat.SetInt("_ZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
        }
        // Colocá-lo na queue 4200, acima das manchas (4000) e bandeiras/retas (4100)
        tmpMat.renderQueue = 4200;
        
        // Adicionar o script para o texto virar sempre para a câmara
        textObj.AddComponent<FaceCamera>();

        return flagRoot;
    }

    /// <summary>
    /// Alterna entre o modo ativo/inativo.
    /// </summary>
    public void ToggleMarkerMode()
    {
        isMarkerModeActive = !isMarkerModeActive;
        Debug.Log($"[SpillMarkerTool] Modo de Anotações: {(isMarkerModeActive ? "ATIVADO" : "DESATIVADO")}");
    }

    /// <summary>
    /// Define explicitamente o estado do modo de marcação.
    /// </summary>
    public void SetMarkerMode(bool state)
    {
        isMarkerModeActive = state;
        Debug.Log($"[SpillMarkerTool] Modo de Anotações: {(isMarkerModeActive ? "ATIVADO" : "DESATIVADO")}");
    }

    public void ConfirmMarkerName()
    {
        if (currentMarkerToName != null && namingInputField != null)
        {
            string markerName = namingInputField.text;

            // Se o utilizador escreveu um nome válido, atualiza. Se estiver vazio/espaços, mantém o "marker X" padrão.
            if (!string.IsNullOrWhiteSpace(markerName))
            {
                // Encontrar o TextMeshPro flutuante e atualizar o nome
                Transform visuals = currentMarkerToName.transform.Find("Visuals");
                if (visuals != null)
                {
                    Transform hoverObj = visuals.Find("HoverName");
                    if (hoverObj != null)
                    {
                        TextMeshPro tmp = hoverObj.GetComponent<TextMeshPro>();
                        if (tmp != null) tmp.text = markerName;
                    }
                }
            }
            
            currentMarkerToName = null;
        }
        else
        {
            // Se não há marcador a ser nomeado, encaminha para a ferramenta de zonas sensíveis
            SpillSensitiveZoneTool zoneTool = FindObjectOfType<SpillSensitiveZoneTool>();
            if (zoneTool != null)
            {
                zoneTool.ConfirmZoneName();
                return;
            }
        }

        if (namingWindow != null) namingWindow.SetActive(false);

        // Voltar a prender o rato e a câmara após confirmar
        LockCamaraLeo camLock = FindObjectOfType<LockCamaraLeo>();
        if (camLock != null) camLock.LockCursor();
    }

    /// <summary>
    /// Conta o número de marcadores ativos na cena que mantiveram o nome padrão "marker X".
    /// </summary>
    private int GetUnnamedMarkerCount()
    {
        int count = 0;
        GameObject[] allObjects = GameObject.FindObjectsOfType<GameObject>();
        foreach (GameObject go in allObjects)
        {
            if (go != null && go.name != null && go.name.StartsWith("SpillMarker_Flag"))
            {
                Transform visuals = go.transform.Find("Visuals");
                if (visuals != null)
                {
                    Transform hoverObj = visuals.Find("HoverName");
                    if (hoverObj != null)
                    {
                        TextMeshPro tmp = hoverObj.GetComponent<TextMeshPro>();
                        if (tmp != null && !string.IsNullOrEmpty(tmp.text))
                        {
                            if (tmp.text.StartsWith("marker ", System.StringComparison.OrdinalIgnoreCase))
                            {
                                count++;
                            }
                        }
                    }
                }
            }
        }
        return count;
    }

    public void CancelMarkerName()
    {
        if (currentMarkerToName != null)
        {
            // Apaga a bandeira se a ação for cancelada
            Destroy(currentMarkerToName);
            currentMarkerToName = null;
        }
        else
        {
            // Se não há marcador a ser cancelado, encaminha para a ferramenta de zonas sensíveis
            SpillSensitiveZoneTool zoneTool = FindObjectOfType<SpillSensitiveZoneTool>();
            if (zoneTool != null)
            {
                zoneTool.CancelZoneName();
                return;
            }
        }

        if (namingWindow != null) namingWindow.SetActive(false);

        // Voltar a prender o rato e a câmara após cancelar
        LockCamaraLeo camLock = FindObjectOfType<LockCamaraLeo>();
        if (camLock != null) camLock.LockCursor();
    }

    /// <summary>
    /// Remove todas as bandeiras/marcadores ativos do mapa.
    /// </summary>
    public void ClearAllMarkers()
    {
        // Cancelar se estiver a editar o nome de uma no momento
        if (namingWindow != null) namingWindow.SetActive(false);
        currentMarkerToName = null;

        GameObject[] allObjects = GameObject.FindObjectsOfType<GameObject>();
        foreach (GameObject go in allObjects)
        {
            if (go != null && go.name != null && go.name.StartsWith("SpillMarker_Flag"))
            {
                Destroy(go);
            }
        }
        Debug.Log("[SpillMarkerTool] Todos os marcadores foram removidos.");
    }

    private bool IsInputFieldFocused()
    {
        if (EventSystem.current == null) return false;
        GameObject selected = EventSystem.current.currentSelectedGameObject;
        if (selected == null) return false;
        
        return selected.GetComponent<TMPro.TMP_InputField>() != null || selected.GetComponent<UnityEngine.UI.InputField>() != null;
    }
}
