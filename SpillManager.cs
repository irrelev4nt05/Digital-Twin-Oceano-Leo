using UnityEngine;
using System.Collections.Generic;
using CesiumForUnity;
using Unity.Mathematics;
using System.Linq;
using System.Collections;
using TMPro; 
using UnityEngine.UI;
using UnityEngine.EventSystems;

public class SpillManager : MonoBehaviour
{
    public static double spillPlaneHeight = -757.0;

    public SpillLoader loader;
    public GameObject spillPrefab;
    public CesiumGeoreference georeference;
    public GameObject cameraObject;

    [Header("UI Janela Player")]
    public TextMeshProUGUI stepText;         
    public TextMeshProUGUI timestampText;    
    public Slider fillProgressBar;          
    public TextMeshProUGUI totalAreaText;    // Campo para exibir a área total das manchas

    [Header("UI Janelas")]
    [Tooltip("Referência ao GameObject da Janela Player.")]
    public GameObject playerWindow;
    [Tooltip("Referência ao GameObject da Janela Data.")]
    public GameObject dataWindow;

    [Header("UI Botão Carregar JSON")]
    [Tooltip("Botão na UI para carregar um ficheiro JSON interativamente. Se deixado vazio, um botão será criado dinamicamente.")]
    public Button loadJsonButton;
    // Speed controlled by four UI buttons (OnClick) — use SetSpeedTo050/100/150/200
    // public TMP_Dropdown speedDropdown; (removed)   

    [Header("Sprites do Botão Play/Pause")]
    public Image playPauseButtonImage; 
    public Sprite playIcon;            
    public Sprite pauseIcon;           

    [Header("Novos Controlos de Fluxo")]
    public Toggle loopToggle;       
    public Toggle reverseToggle;    

    [Header("Ajustes de Altura")]
    public float heightOffset = 0.0f; 

    [Header("Configuração de Altitude e Ângulo")]
    [Tooltip("Altitude inicial da câmara no espaço (em metros) antes de carregar o JSON.")]
    public double initialSpaceAltitude = 1500000.0;
    [Tooltip("Rotação Yaw inicial da câmara no espaço (em graus).")]
    public float initialSpaceYaw = 355.997528f;

    [Header("Shader References (Evita Stripping no Build)")]
    [Tooltip("Referência ao Shader Custom/SpillDecalShader.")]
    public Shader spillDecalShader;
    [Tooltip("Referência ao Shader Custom/OverlayShader.")]
    public Shader overlayShader;

    private List<GameObject> activeSpills = new List<GameObject>();
    private int currentStep = 0;
    public int CurrentStep => currentStep;
    private int totalSteps = 0;
    private bool isInitialized = false;
    [HideInInspector]
    public bool isZooming = false;
    private bool showSpills = true;
    
    private bool isPlaying = false;
    private float playTimer = 0.0f;
    private float timeBetweenSteps = 1.0f; 

    private bool isUpdatingUIInternally = false;
    private float originalCameraFarClip = 5000f;

    void Start()
    {
        // Forçamos o heightOffset a 0.5f em execução para garantir que as manchas
        // ficam ligeiramente acima da água física, evitando Z-fighting e cortes pela curvatura do mar,
        // mas mantendo o aspeto visual colado à água.
        heightOffset = 0.5f;

        if (georeference == null) georeference = FindObjectOfType<CesiumGeoreference>();
        if (cameraObject == null) cameraObject = Camera.main.gameObject;

        // Guardar o Far Clip Plane original da câmara
        Camera cam = cameraObject.GetComponent<Camera>() ?? Camera.main;
        if (cam != null)
        {
            originalCameraFarClip = cam.farClipPlane;
        }

        // Se o utilizador configurou um botão no Inspector, associa-o
        if (loadJsonButton != null)
        {
            loadJsonButton.onClick.RemoveAllListeners();
            loadJsonButton.onClick.AddListener(OpenLoadFileDialog);
        }

        // Tentar encontrar as janelas dinamicamente na cena caso não estejam atribuídas
        if (playerWindow == null)
        {
            foreach (var dragHandler in FindObjectsOfType<UIDragHandler>(true))
            {
                string name = dragHandler.gameObject.name.ToLower();
                string targetName = dragHandler.windowToMove != null ? dragHandler.windowToMove.gameObject.name.ToLower() : "";
                if (name.Contains("player") || targetName.Contains("player"))
                {
                    playerWindow = dragHandler.windowToMove != null ? dragHandler.windowToMove.gameObject : dragHandler.gameObject;
                    break;
                }
            }
        }

        if (dataWindow == null)
        {
            foreach (var dragHandler in FindObjectsOfType<UIDragHandler>(true))
            {
                string name = dragHandler.gameObject.name.ToLower();
                string targetName = dragHandler.windowToMove != null ? dragHandler.windowToMove.gameObject.name.ToLower() : "";
                if (name.Contains("data") || targetName.Contains("data"))
                {
                    dataWindow = dragHandler.windowToMove != null ? dragHandler.windowToMove.gameObject : dragHandler.gameObject;
                    break;
                }
            }
        }

        // Inicializa automaticamente se já existir um ficheiro associado por defeito
        if (loader.jsonFile != null || loader.GetTotalSteps() > 0)
        {
            SetWindowActive(playerWindow, true);
            SetWindowActive(dataWindow, false); // Começa fechada
            if (loadJsonButton != null)
            {
                loadJsonButton.gameObject.SetActive(false);
            }
            StartCoroutine(DelayedStart());
        }
        else
        {
            // Começa no espaço no início do programa diretamente acima das coordenadas do georeference
            PositionCameraInSpace(georeference.latitude, georeference.longitude, (float)georeference.height);
            
            // Fechar janelas inicialmente
            SetWindowActive(playerWindow, false);
            SetWindowActive(dataWindow, false);

            Debug.Log("[SpillManager] Nenhum JSON carregado por defeito. Posicionado no espaço. Use o botão ou a tecla 'O' para abrir o seletor.");
        }
    }

    /// <summary>
    /// Posiciona a câmara no espaço a 10.000 km de altitude sobre as coordenadas geográficas indicadas.
    /// </summary>
    private void PositionCameraInSpace(double lat, double lon, float terrainHeight)
    {
        double finalCamHeight = (double)terrainHeight + initialSpaceAltitude;
        double3 ecefPos = CesiumWgs84Ellipsoid.LongitudeLatitudeHeightToEarthCenteredEarthFixed(new double3(lon, lat, finalCamHeight));
        double3 unityPosDouble = georeference.TransformEarthCenteredEarthFixedPositionToUnity(ecefPos);
        cameraObject.transform.position = new Vector3((float)unityPosDouble.x, (float)unityPosDouble.y, (float)unityPosDouble.z);
        cameraObject.transform.rotation = Quaternion.Euler(90f, initialSpaceYaw, 0f);

        // Aumentar o Far Clip Plane para conseguir ver a Terra do espaço
        Camera cam = cameraObject.GetComponent<Camera>() ?? Camera.main;
        if (cam != null)
        {
            cam.farClipPlane = 20000000f; // 20.000 km
        }
    }

    /// <summary>
    /// Ativa ou desativa uma janela de UI utilizando o componente apropriado (UIDragHandler, CanvasGroup ou SetActive).
    /// </summary>
    private void SetWindowActive(GameObject windowGo, bool active)
    {
        if (windowGo == null) return;

        // 1. Tenta obter o UIDragHandler
        var dragHandler = windowGo.GetComponent<UIDragHandler>();
        if (dragHandler != null)
        {
            if (active) dragHandler.OpenWindow();
            else dragHandler.CloseWindow();
            return;
        }

        // 2. Tenta obter o UIWindowController
        var windowController = windowGo.GetComponent<UIWindowController>();
        if (windowController != null)
        {
            if (active) windowController.OpenWindow();
            else windowController.CloseWindow();
            return;
        }

        // 3. Tenta obter o CanvasGroup
        var canvasGroup = windowGo.GetComponent<CanvasGroup>();
        if (canvasGroup != null)
        {
            canvasGroup.alpha = active ? 1f : 0f;
            canvasGroup.blocksRaycasts = active;
            canvasGroup.interactable = active;
            return;
        }

        // 4. Fallback para SetActive
        windowGo.SetActive(active);
    }

    void Update()
    {
        // Atalho de teclado para abrir o seletor de arquivos de forma rápida (Tecla O)
        if (Input.GetKeyDown(KeyCode.O) && !IsInputFieldFocused())
        {
            OpenLoadFileDialog();
        }

        if (!isInitialized || totalSteps == 0) return;

        if (isPlaying)
        {
            playTimer += Time.deltaTime;
            if (playTimer >= timeBetweenSteps)
            {
                playTimer = 0.0f;
                AdvanceTimeline();
            }
        }

        // Atualiza o texto da área total a cada frame (ideal para ver a evolução contínua durante o morph)
        UpdateTotalAreaUI();
    }

    /// <summary>
    /// Abre uma janela de diálogo nativa do sistema operativo para selecionar e carregar um ficheiro JSON do PC.
    /// </summary>
    public void OpenLoadFileDialog()
    {
        string title = "Selecionar Ficheiro JSON de Derrame de Óleo";
        string defaultPath = System.IO.Path.Combine(Application.dataPath, "Inputs");
        if (!System.IO.Directory.Exists(defaultPath))
        {
            defaultPath = Application.dataPath;
        }

        string filePath = WindowsFileDialog.OpenFile(title, defaultPath, "json");
        if (!string.IsNullOrEmpty(filePath))
        {
            StartCoroutine(InitializeFromSelectedFile(filePath));
        }
    }

    /// <summary>
    /// Carrega o JSON a partir do caminho indicado e reinicia a simulação e posição da câmara.
    /// </summary>
    IEnumerator InitializeFromSelectedFile(string filePath)
    {
        isInitialized = false;
        isPlaying = false;
        currentStep = 0;
        playTimer = 0.0f;

        // Limpar manchas de simulações anteriores antes de reconstruir
        ClearActiveSpills();

        // Notificar o LockCamaraLeo para resetar os limites de altura e libertar o rato
        LockCamaraLeo lockCam = cameraObject.GetComponent<LockCamaraLeo>() ?? FindObjectOfType<LockCamaraLeo>();
        if (lockCam != null)
        {
            lockCam.ResetHeightLimitAndLock();
        }

        // Limpar medições anteriores
        var measurementTool = FindObjectOfType<SpillMeasurementTool>();
        if (measurementTool != null)
        {
            measurementTool.ResetMeasurement();
        }

        // Limpar marcadores anteriores
        var markerTool = FindObjectOfType<SpillMarkerTool>();
        if (markerTool != null)
        {
            markerTool.ClearAllMarkers();
        }

        // Limpar zonas sensíveis anteriores
        var sensitiveZoneTool = FindObjectOfType<SpillSensitiveZoneTool>();
        if (sensitiveZoneTool != null)
        {
            sensitiveZoneTool.ClearAllSensitiveZones();
        }

        if (loader.LoadJsonFromFile(filePath))
        {
            // Desativar o botão de carregar JSON ao iniciar a simulação com sucesso
            if (loadJsonButton != null)
            {
                loadJsonButton.gameObject.SetActive(false);
            }

            // Ativar as janelas de UI (a janela Data/medições começa fechada)
            SetWindowActive(playerWindow, true);
            SetWindowActive(dataWindow, false);

            totalSteps = loader.GetTotalSteps();
            Debug.Log($"[SpillManager] Ficheiro {System.IO.Path.GetFileName(filePath)} carregado. Inicializando simulação com {totalSteps} passos.");
            yield return StartCoroutine(DelayedStart());
        }
        else
        {
            Debug.LogError("[SpillManager] Erro ao carregar o ficheiro JSON selecionado.");
        }
    }

    private void ClearActiveSpills()
    {
        foreach (var go in activeSpills)
        {
            if (go != null) Destroy(go);
        }
        activeSpills.Clear();

        var currentsGrid = FindObjectOfType<SpillCurrentsGrid>();
        if (currentsGrid != null)
        {
            currentsGrid.ClearGrid();
        }
    }

    IEnumerator DelayedStart()
    {
        totalSteps = loader.GetTotalSteps();
        if (totalSteps == 0) yield break;

        // 1. Obter coordenadas horizontais iniciais do primeiro spill (Timestep 0)
        double mainLat = 0;
        double mainLon = 0;
        var firstSpills = loader.GetSpillsFromTimestamp(0);
        if (firstSpills != null && firstSpills.Count > 0)
        {
            mainLat = firstSpills[0].points.Average(p => p.x);
            mainLon = firstSpills[0].points.Average(p => p.y);
        }

        // 2. Definir a origem provisória do georeference (com altura aproximada do mar de -757.0m)
        // Isso reposiciona o espaço do Unity na região do derrame
        float tempHeight = -757.0f;
        georeference.SetOriginLongitudeLatitudeHeight(mainLon, mainLat, tempHeight);

        // Posicionar a câmara no espaço logo acima das novas coordenadas geográficas
        PositionCameraInSpace(mainLat, mainLon, tempHeight);

        // 3. Executar o zoom-in cinematográfico do espaço até à Terra
        // Isso começará no espaço (10.000 km) e descerá até ao mar (+400m) em 4.5 segundos.
        // Enquanto a câmara desce, o Cesium vai carregando dinamicamente os tiles 3D em detalhe crescente!
        float zoomDuration = 4.5f;
        yield return StartCoroutine(ZoomInCameraRoutine(mainLat, mainLon, tempHeight, zoomDuration));

        // 4. Aguardar até o Cesium carregar os colisores na nova área (máximo 4 segundos extra, embora provavelmente já estejam carregados)
        float elapsed = 0f;
        float detectedHeight = tempHeight;
        while (elapsed < 4.0f)
        {
            float h;
            if (TryGetRaycastHeight(mainLat, mainLon, out h)) // O colisor do Cesium carregou e retornou a altura real
            {
                detectedHeight = h;
                break;
            }
            elapsed += 0.5f;
            yield return new WaitForSeconds(0.5f);
        }

        // 5. Ajustar a origem definitiva do georeference com a altura real detetada (ou fallback)
        float finalHeight = detectedHeight + heightOffset;
        spillPlaneHeight = (double)finalHeight;
        georeference.SetOriginLongitudeLatitudeHeight(mainLon, mainLat, finalHeight);

        // Notificar o LockCamaraLeo
        LockCamaraLeo lockCam = cameraObject.GetComponent<LockCamaraLeo>() ?? FindObjectOfType<LockCamaraLeo>();
        if (lockCam != null)
        {
            lockCam.UpdateSeaLevelHeight(spillPlaneHeight);
        }

        // Atualizar a posição do sistema de correntes
        var currentsAnchor = FindObjectOfType<SpillCurrentsAnchor>();
        if (currentsAnchor != null)
        {
            currentsAnchor.UpdatePosition();
        }

        // 6. Teleportar a câmara definitivamente para a altura correta do mar + 400m
        TeleportCamera(mainLat, mainLon, finalHeight);

        if (fillProgressBar != null)
        {
            fillProgressBar.minValue = 0;
            fillProgressBar.maxValue = totalSteps - 1;
            fillProgressBar.value = 0;
            fillProgressBar.interactable = true;
            fillProgressBar.onValueChanged.RemoveAllListeners();
            fillProgressBar.onValueChanged.AddListener(OnProgressBarDragged);
        }

        UpdatePlayPauseIcon();

        isInitialized = true;
        
        // Inicializa a exibição. Como a origem/câmara já estão no sítio correto e os tiles carregados,
        // o raycast interno vai ler exatamente a altura correta de forma instantânea.
        UpdateDisplay(currentStep, true);
    }

    /// <summary>
    /// Realiza uma interpolação logarítmica (zoom) suave do espaço (10.000 km) até à altitude de observação (400m).
    /// Evita NaNs utilizando a altitude acima do mar e aumenta temporariamente o Far Clip Plane da câmara.
    /// </summary>
    IEnumerator ZoomInCameraRoutine(double targetLat, double targetLon, float targetHeight, float duration)
    {
        isZooming = true;
        // Mantemos o CesiumGlobeAnchor na câmara pois o CesiumOriginShift depende dele.

        // Ajustar temporariamente o Far Clip Plane da câmara para conseguir renderizar a Terra do espaço
        Camera cam = cameraObject.GetComponent<Camera>() ?? Camera.main;
        if (cam != null)
        {
            cam.farClipPlane = 20000000f; // 20.000 km
        }

        // Usamos a altitude relativa ao mar para a interpolação logarítmica para evitar NaNs (alturas elipsoidais podem ser negativas)
        double startAltitude = 1500000.0; // 1.500 km acima do mar
        double targetAltitude = 400.0;    // 400m acima do mar

        double logStart = math.log10(startAltitude);
        double logTarget = math.log10(targetAltitude);

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / duration;
            
            // Curva de transição suave
            float smoothT = Mathf.SmoothStep(0f, 1f, t);

            // Interpolação logarítmica na altitude acima do mar (velocidade proporcional à distância)
            double logCurrent = math.lerp(logStart, logTarget, smoothT);
            double currentAltitude = math.pow(10, logCurrent);

            // Altura elipsoidal absoluta = altura do mar + altitude da câmara
            double currentHeight = (double)targetHeight + currentAltitude;

            // Converter latitude, longitude, altura em ECEF e depois em posição local do Unity
            double3 ecefPos = CesiumWgs84Ellipsoid.LongitudeLatitudeHeightToEarthCenteredEarthFixed(new double3(targetLon, targetLat, currentHeight));
            double3 unityPosDouble = georeference.TransformEarthCenteredEarthFixedPositionToUnity(ecefPos);
            Vector3 unityPos = new Vector3((float)unityPosDouble.x, (float)unityPosDouble.y, (float)unityPosDouble.z);

            cameraObject.transform.position = unityPos;
            
            // Mantém a câmara a olhar verticalmente para a Terra com a rotação de yaw desejada
            cameraObject.transform.rotation = Quaternion.Euler(90f, initialSpaceYaw, 0f);

            yield return null;
        }

        // Posicionamento exato no fim da aproximação
        double finalCamHeight = (double)targetHeight + targetAltitude;
        double3 finalEcefPos = CesiumWgs84Ellipsoid.LongitudeLatitudeHeightToEarthCenteredEarthFixed(new double3(targetLon, targetLat, finalCamHeight));
        double3 finalUnityPosDouble = georeference.TransformEarthCenteredEarthFixedPositionToUnity(finalEcefPos);
        cameraObject.transform.position = new Vector3((float)finalUnityPosDouble.x, (float)finalUnityPosDouble.y, (float)finalUnityPosDouble.z);
        cameraObject.transform.rotation = Quaternion.Euler(90f, initialSpaceYaw, 0f);

        // Restaurar o Far Clip Plane original para manter a performance do jogo
        if (cam != null)
        {
            cam.farClipPlane = originalCameraFarClip;
        }
        isZooming = false;
    }

    public void TogglePlayPause()
    {
        isPlaying = !isPlaying;
        playTimer = 0.0f; 

        if (isPlaying) { /* speed set via buttons; nothing to update here */ }
        UpdatePlayPauseIcon();
    }

    void UpdatePlayPauseIcon()
    {
        if (playPauseButtonImage != null)
        {
            playPauseButtonImage.sprite = isPlaying ? pauseIcon : playIcon;
        }
    }

    public void SkipForward()
    {
        if (!isInitialized || totalSteps == 0) return;
        if (isPlaying) TogglePlayPause();

        if (currentStep < totalSteps - 1)
        {
            currentStep++;
            UpdateDisplay(currentStep, false);
        }
        else if (loopToggle != null && loopToggle.isOn)
        {
            currentStep = 0;
            UpdateDisplay(currentStep, false);
        }
    }

    public void SkipBackward()
    {
        if (!isInitialized || totalSteps == 0) return;
        if (isPlaying) TogglePlayPause();

        if (currentStep > 0)
        {
            currentStep--;
            UpdateDisplay(currentStep, false);
        }
        else if (loopToggle != null && loopToggle.isOn)
        {
            currentStep = totalSteps - 1;
            UpdateDisplay(currentStep, false);
        }
    }

    // GameObjects associados aos 4 botões de velocidade (atribuir no Inspector)
    public GameObject speedObj050;
    public GameObject speedObj100;
    public GameObject speedObj150;
    public GameObject speedObj200;

    // Métodos públicos chamados pelos 4 botões de velocidade (ligar via OnClick no Inspector)
    public void SetSpeedTo050() { SetSpeedFromCaller(0.5f); }
    public void SetSpeedTo100() { SetSpeedFromCaller(1.0f); }
    public void SetSpeedTo150() { SetSpeedFromCaller(1.5f); }
    public void SetSpeedTo200() { SetSpeedFromCaller(2.0f); }

    // Usa o GameObject que chamou o método para ativar/desativar a imagem correspondente
    void SetSpeedFromCaller(float speed)
    {
        timeBetweenSteps = speed;

        // Desativa todas as Images primeiro
        if (speedObj050 != null) { var img = speedObj050.GetComponent<Image>(); if (img != null) img.enabled = false; }
        if (speedObj100 != null) { var img = speedObj100.GetComponent<Image>(); if (img != null) img.enabled = false; }
        if (speedObj150 != null) { var img = speedObj150.GetComponent<Image>(); if (img != null) img.enabled = false; }
        if (speedObj200 != null) { var img = speedObj200.GetComponent<Image>(); if (img != null) img.enabled = false; }

        // Tenta obter o GameObject que disparou o evento (via EventSystem)
        GameObject caller = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        if (caller != null)
        {
            // Verifica se o caller é (ou está dentro) do GameObject associado a cada opção
            if (speedObj050 != null && (caller == speedObj050 || caller.transform.IsChildOf(speedObj050.transform)))
            {
                var img = speedObj050.GetComponent<Image>(); if (img != null) img.enabled = true; return;
            }
            if (speedObj100 != null && (caller == speedObj100 || caller.transform.IsChildOf(speedObj100.transform)))
            {
                var img = speedObj100.GetComponent<Image>(); if (img != null) img.enabled = true; return;
            }
            if (speedObj150 != null && (caller == speedObj150 || caller.transform.IsChildOf(speedObj150.transform)))
            {
                var img = speedObj150.GetComponent<Image>(); if (img != null) img.enabled = true; return;
            }
            if (speedObj200 != null && (caller == speedObj200 || caller.transform.IsChildOf(speedObj200.transform)))
            {
                var img = speedObj200.GetComponent<Image>(); if (img != null) img.enabled = true; return;
            }
        }

        // fallback: ativa por valor (só as Images)
        if (Mathf.Approximately(speed, 0.5f) && speedObj050 != null) { var img = speedObj050.GetComponent<Image>(); if (img != null) img.enabled = true; }
        if (Mathf.Approximately(speed, 1.0f) && speedObj100 != null) { var img = speedObj100.GetComponent<Image>(); if (img != null) img.enabled = true; }
        if (Mathf.Approximately(speed, 1.5f) && speedObj150 != null) { var img = speedObj150.GetComponent<Image>(); if (img != null) img.enabled = true; }
        if (Mathf.Approximately(speed, 2.0f) && speedObj200 != null) { var img = speedObj200.GetComponent<Image>(); if (img != null) img.enabled = true; }
    }

    // Botão Replay: volta ao primeiro step
    public void Replay() {
        if (!isInitialized || totalSteps == 0) return;
        if (isPlaying) {
            isPlaying = false;
            UpdatePlayPauseIcon();
        }
        currentStep = 0;
        playTimer = 0f;
        UpdateDisplay(currentStep, false);
    }

    void AdvanceTimeline()
    {
        bool isReverse = reverseToggle != null && reverseToggle.isOn;
        bool isLoop = loopToggle != null && loopToggle.isOn;

        if (!isReverse)
        {
            if (currentStep < totalSteps - 1)
            {
                currentStep++;
                UpdateDisplay(currentStep, false);
            }
            else if (isLoop)
            {
                currentStep = 0;
                UpdateDisplay(currentStep, false);
            }
            else
            {
                TogglePlayPause(); 
            }
        }
        else
        {
            if (currentStep > 0)
            {
                currentStep--;
                UpdateDisplay(currentStep, false);
            }
            else if (isLoop)
            {
                currentStep = totalSteps - 1;
                UpdateDisplay(currentStep, false);
            }
            else
            {
                TogglePlayPause(); 
            }
        }
    }

    public void OnProgressBarDragged(float value)
    {
        if (isUpdatingUIInternally || !isInitialized) return;

        int targetStep = Mathf.RoundToInt(value);

        if (targetStep != currentStep && targetStep >= 0 && targetStep < totalSteps)
        {
            currentStep = targetStep;
            playTimer = 0.0f; 
            UpdateDisplay(currentStep, false);
        }
    }

    public void UpdateDisplay(int index, bool isInitialLoad)
    {
        List<SpillLoader.OilSpillData> allSpills = loader.GetSpillsFromTimestamp(index)
                                                         .OrderByDescending(s => s.points.Count).ToList();
        string currentTime = GetTimestampString(index);

        if (allSpills.Count == 0) 
        { 
            foreach (GameObject g in activeSpills) if (g != null) Destroy(g);
            activeSpills.Clear();
            UpdateUI(currentTime); 
            return; 
        }

        double mainLat = allSpills[0].points.Average(p => p.x);
        double mainLon = allSpills[0].points.Average(p => p.y);
        
        float finalHeight = (float)spillPlaneHeight;

        if (!isInitialLoad)
        {
            // Converter a posição atual da câmara para coordenadas ECEF absolutas antes de mover a origem
            double3 oldCamPosDouble = new double3(cameraObject.transform.position.x, cameraObject.transform.position.y, cameraObject.transform.position.z);
            double3 oldCamEcef = georeference.TransformUnityPositionToEarthCenteredEarthFixed(oldCamPosDouble);
            Quaternion oldCamRot = cameraObject.transform.rotation;

            georeference.SetOriginLongitudeLatitudeHeight(mainLon, mainLat, finalHeight);

            // Converter de ECEF para o novo sistema de coordenadas locais do Unity (com a nova origem)
            double3 newCamPosDouble = georeference.TransformEarthCenteredEarthFixedPositionToUnity(oldCamEcef);
            cameraObject.transform.position = new Vector3((float)newCamPosDouble.x, (float)newCamPosDouble.y, (float)newCamPosDouble.z);
            cameraObject.transform.rotation = oldCamRot;
        }
        else
        {
            georeference.SetOriginLongitudeLatitudeHeight(mainLon, mainLat, finalHeight);
            TeleportCamera(mainLat, mainLon, finalHeight);
        }

        // --- MANCHAS DE ÓLEO ---
        List<GameObject> nextActiveSpills = new List<GameObject>();

        for (int i = 0; i < allSpills.Count; i++)
        {
            double layerHeight = (double)finalHeight + (i * 2.0);
            double avgLat = allSpills[i].points.Average(p => p.x);
            double avgLon = allSpills[i].points.Average(p => p.y);

            GameObject go;

            // SE A MANCHA JÁ EXISTE: Mantemos o seu CesiumGlobeAnchor intacto no sítio original!
            if (i < activeSpills.Count && activeSpills[i] != null)
            {
                go = activeSpills[i];
                nextActiveSpills.Add(go);

                // IMPORTANTE: Removemo a linha que forçava o anchor a mudar a Longitude/Latitude a cada frame.
                // Isso elimina por completo qualquer salto mecânico (teleporte) da mancha.

                SpillPolygonRenderer spr = go.GetComponent<SpillPolygonRenderer>();
                if (spr != null) 
                {
                    // Fornece as coordenadas do novo Step para serem calculadas e interpoladas no espaço local
                    spr.MorphToNewShape(allSpills[i].points, layerHeight, timeBetweenSteps * 0.95f);
                }

                // Aplicar visibilidade
                var mr = go.GetComponent<MeshRenderer>();
                if (mr != null) mr.enabled = showSpills;
                var mc = go.GetComponent<MeshCollider>();
                if (mc != null) mc.enabled = showSpills;
            }
            else
            {
                // Criado apenas no primeiro frame absoluto ou caso surja uma mancha solta nova
                go = Instantiate(spillPrefab, georeference.transform);
                nextActiveSpills.Add(go);

                CesiumGlobeAnchor anchor = go.GetComponent<CesiumGlobeAnchor>() ?? go.AddComponent<CesiumGlobeAnchor>();
                anchor.longitudeLatitudeHeight = new double3(avgLon, avgLat, layerHeight);

                SpillPolygonRenderer spr = go.GetComponent<SpillPolygonRenderer>();
                if (spr != null) spr.RenderPolygon(allSpills[i].points, allSpills[i].color, layerHeight, i);

                // Aplicar visibilidade
                var mr = go.GetComponent<MeshRenderer>();
                if (mr != null) mr.enabled = showSpills;
                var mc = go.GetComponent<MeshCollider>();
                if (mc != null) mc.enabled = showSpills;
            }
        }

        if (activeSpills.Count > allSpills.Count)
        {
            for (int i = allSpills.Count; i < activeSpills.Count; i++)
            {
                if (activeSpills[i] != null) Destroy(activeSpills[i]);
            }
        }

        activeSpills = nextActiveSpills;

        UpdateUI(currentTime);

        if (activeSpills.Count > 0 && activeSpills[0] != null)
        {
            SpillPolygonRenderer.ReferenceHigh = activeSpills[0].transform.position.y;
        }

        var currentsGrid = FindObjectOfType<SpillCurrentsGrid>();
        if (currentsGrid != null)
        {
            currentsGrid.UpdateGrid(index);
        }
    }

    void UpdateUI(string timeStr) 
    { 
        if (stepText != null) stepText.text = $"Step: {currentStep + 1}/{totalSteps}"; 
        if (timestampText != null) timestampText.text = timeStr;
        
        if (fillProgressBar != null)
        {
            isUpdatingUIInternally = true;
            fillProgressBar.value = currentStep;
            isUpdatingUIInternally = false;
        }
    }

    float GetRaycastHeight(double lat, double lon)
    {
        float h;
        TryGetRaycastHeight(lat, lon, out h);
        return h;
    }

    bool TryGetRaycastHeight(double lat, double lon, out float height)
    {
        double3 ecefOrigin = CesiumWgs84Ellipsoid.LongitudeLatitudeHeightToEarthCenteredEarthFixed(new double3(lon, lat, 2000.0));
        double3 unityOrigin = georeference.TransformEarthCenteredEarthFixedPositionToUnity(ecefOrigin);
        Vector3 origin = new Vector3((float)unityOrigin.x, (float)unityOrigin.y, (float)unityOrigin.z);

        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, 5000f);
        
        // Ordenar os hits por distância (do mais próximo ao mais distante)
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (var hit in hits)
        {
            GameObject hitObj = hit.collider.gameObject;

            // Ignorar a própria câmara, o player rig (pai) ou objetos filhos da câmara
            if (hitObj == cameraObject || hitObj.transform.IsChildOf(cameraObject.transform) || cameraObject.transform.IsChildOf(hitObj.transform) || hitObj.name.ToLower().Contains("player"))
                continue;

            // Ignorar marcadores, boias, flags ou ferramentas de medição criadas pelo utilizador
            string nameLower = hitObj.name.ToLower();
            if (nameLower.Contains("marker") || nameLower.Contains("flag") || nameLower.Contains("measure") || nameLower.Contains("line"))
                continue;

            double3 hitEcef = georeference.TransformUnityPositionToEarthCenteredEarthFixed(new double3(hit.point.x, hit.point.y, hit.point.z));
            height = (float)CesiumWgs84Ellipsoid.EarthCenteredEarthFixedToLongitudeLatitudeHeight(hitEcef).z;
            return true;
        }

        height = -757.0f;
        return false;
    }

    void TeleportCamera(double lat, double lon, float terrainHeight)
    {
        // Mantemos o CesiumGlobeAnchor na câmara pois o CesiumOriginShift depende dele.

        double finalCamHeight = (double)terrainHeight + 400.0;
        double3 ecefPos = CesiumWgs84Ellipsoid.LongitudeLatitudeHeightToEarthCenteredEarthFixed(new double3(lon, lat, finalCamHeight));
        double3 teleportPosDouble = georeference.TransformEarthCenteredEarthFixedPositionToUnity(ecefPos);
        cameraObject.transform.position = new Vector3((float)teleportPosDouble.x, (float)teleportPosDouble.y, (float)teleportPosDouble.z);
        cameraObject.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
    }

    string GetTimestampString(int index)
    {
        try {
            string jsonText = loader.GetJsonText();
            if (string.IsNullOrEmpty(jsonText)) return "Data Indisponível";
            var data = Newtonsoft.Json.Linq.JObject.Parse(jsonText);
            return data["spill"][index]["timestamp"].ToString();
        } catch {
            return "Data Indisponível";
        }
    }
    
    int GetTotalTimestamps() { 
        string jsonText = loader.GetJsonText();
        if (string.IsNullOrEmpty(jsonText)) return 0;
        return Newtonsoft.Json.Linq.JObject.Parse(jsonText)["spill"].Count(); 
    }

    /// <summary>
    /// Calcula a área da maior mancha de óleo ativa (uma vez que estão sobrepostas) e atualiza o componente de UI.
    /// </summary>
    void UpdateTotalAreaUI()
    {
        if (totalAreaText == null) return;

        if (!showSpills)
        {
            totalAreaText.text = "--- km²";
            return;
        }

        float maxArea = 0f;
        foreach (var go in activeSpills)
        {
            if (go != null)
            {
                var spr = go.GetComponent<SpillPolygonRenderer>();
                if (spr != null)
                {
                    float area = spr.GetCurrentArea();
                    if (area > maxArea)
                    {
                        maxArea = area;
                    }
                }
            }
        }

        // Converte de m² para km² (1 km² = 1.000.000 m²)
        float maxAreaKm2 = maxArea / 1000000f;

        totalAreaText.text = $"{maxAreaKm2:F2} km²";
    }

    public void ToggleSpills(bool show)
    {
        Debug.Log($"[SpillManager] ToggleSpills({show}) chamada. Estado anterior: {showSpills}");
        showSpills = show;
        foreach (var go in activeSpills)
        {
            if (go != null)
            {
                var mr = go.GetComponent<MeshRenderer>();
                if (mr != null) mr.enabled = showSpills;
                var mc = go.GetComponent<MeshCollider>();
                if (mc != null) mc.enabled = showSpills;
            }
        }
        UpdateTotalAreaUI();
    }

    // Sobrecarga sem parâmetros para funcionar perfeitamente mesmo sem passar booleano dinâmico
    public void ToggleSpills()
    {
        ToggleSpills(!showSpills);
    }

    public void ToggleSensitiveZones(bool show)
    {
        Debug.Log($"[SpillManager] ToggleSensitiveZones({show}) chamada.");
        var sensitiveZoneTool = FindObjectOfType<SpillSensitiveZoneTool>();
        if (sensitiveZoneTool != null)
        {
            sensitiveZoneTool.SetShowSensitiveZones(show);
        }
    }

    // Sobrecarga sem parâmetros para zonas sensíveis
    public void ToggleSensitiveZones()
    {
        var sensitiveZoneTool = FindObjectOfType<SpillSensitiveZoneTool>();
        if (sensitiveZoneTool != null)
        {
            ToggleSensitiveZones(!sensitiveZoneTool.ShowSensitiveZones);
        }
    }

    public void ToggleCurrents(bool show)
    {
        Debug.Log($"[SpillManager] ToggleCurrents({show}) chamada.");
        var currentsGrid = FindObjectOfType<SpillCurrentsGrid>();
        if (currentsGrid != null)
        {
            currentsGrid.SetShowArrows(show);
        }
    }

    // Sobrecarga sem parâmetros para correntes
    public void ToggleCurrents()
    {
        var currentsGrid = FindObjectOfType<SpillCurrentsGrid>();
        if (currentsGrid != null)
        {
            ToggleCurrents(!currentsGrid.showArrows);
        }
    }

    private bool IsInputFieldFocused()
    {
        if (EventSystem.current == null) return false;
        GameObject selected = EventSystem.current.currentSelectedGameObject;
        if (selected == null) return false;
        
        return selected.GetComponent<TMPro.TMP_InputField>() != null || selected.GetComponent<InputField>() != null;
    }
}