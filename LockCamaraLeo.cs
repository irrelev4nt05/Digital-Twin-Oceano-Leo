using UnityEngine;
using UnityEngine.EventSystems;
using System.Collections;
using CesiumForUnity; // Namespace do Cesium
using Unity.Mathematics; // Namespace do double3

public class LockCamaraLeo : MonoBehaviour
{
    private CesiumCameraController cesiumCam;
    private CesiumGeoreference georef;

    [Header("Limites da Câmara")]
    [Tooltip("Distância mínima (em metros) que a câmara deve manter acima do nível do mar.")]
    public float minHeightAboveSea = 5.0f;

    private double seaLevelEllipsoidHeight = -757.0;
    private bool isInitialized = false;

    void Start()
    {
        // Procura o componente do Cesium na Main Camera ou no objeto atual
        cesiumCam = FindObjectOfType<CesiumCameraController>();
        georef = FindObjectOfType<CesiumGeoreference>();

        // Verifica se há alguma simulação ativa ou ficheiro por carregar.
        // Se não houver, mantemos o cursor desbloqueado para que o utilizador possa carregar no botão!
        SpillManager manager = FindObjectOfType<SpillManager>();
        bool hasDefaultFile = manager != null && manager.loader != null && (manager.loader.jsonFile != null || manager.loader.GetTotalSteps() > 0);

        if (hasDefaultFile)
        {
            LockCursor();
        }
        else
        {
            StartCoroutine(UnlockCursorOnStartupRoutine());
        }

        // Inicia a corrotina para capturar a altura do mar assim que o mapa e manchas carregarem
        StartCoroutine(InitializeHeightLimit());
    }

    private IEnumerator UnlockCursorOnStartupRoutine()
    {
        // Espera um frame para garantir que os outros scripts (como CesiumCameraController) já inicializaram
        yield return null;
        UnlockCursor();
        
        // Sobrescrever a rotação da câmara para o valor correto pretendido pelo utilizador (usando o yaw de SpillManager se existir)
        SpillManager manager = FindObjectOfType<SpillManager>();
        float yaw = (manager != null) ? manager.initialSpaceYaw : 355.997528f;
        transform.rotation = Quaternion.Euler(90f, yaw, 0f);
    }

    void Update()
    {
        // Se estiver no processo de zoom cinemático, bloqueia inputs de movimento/rotação da câmara e mantém o rato livre
        SpillManager manager = FindObjectOfType<SpillManager>();
        if (manager != null && manager.isZooming)
        {
            if (Cursor.lockState != CursorLockMode.None)
            {
                UnlockCursor();
            }
            return;
        }

        // Se carregares no ESC, libertas o rato e congelas a câmara
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            UnlockCursor();
        }
        
        // Se clicares no ecrã fora da UI, voltas a prender o rato e a câmara reativa
        if (Input.GetMouseButtonDown(0))
        {
            // Se a janela de nomenclatura estiver ativa, não prender o cursor
            bool isNamingActive = false;
            var markerTool = FindObjectOfType<SpillMarkerTool>();
            if (markerTool != null && markerTool.namingWindow != null && markerTool.namingWindow.activeSelf)
            {
                isNamingActive = true;
            }
            var sensitiveZoneTool = FindObjectOfType<SpillSensitiveZoneTool>();
            if (sensitiveZoneTool != null && sensitiveZoneTool.namingWindow != null && sensitiveZoneTool.namingWindow.activeSelf)
            {
                isNamingActive = true;
            }

            if (!isNamingActive && !EventSystem.current.IsPointerOverGameObject())
            {
                LockCursor();
            }
        }

        // Garante que o estado se mantém se o rato estiver bloqueado
        if (Cursor.lockState == CursorLockMode.Locked)
        {
            Cursor.visible = false;
        }
    }

    private IEnumerator InitializeHeightLimit()
    {
        // Aguardar até o Georeference e a Main Camera estarem disponíveis
        while (georef == null)
        {
            georef = FindObjectOfType<CesiumGeoreference>();
            yield return null;
        }

        // Aguardar até que a primeira mancha de óleo seja instanciada (garante que o SpillManager já calculou a altura correta do mar)
        while (FindObjectOfType<SpillPolygonRenderer>() == null)
        {
            yield return null;
        }

        // Captura a altura elipsoidal absoluta do nível do mar apenas uma vez na inicialização.
        // Isto evita conflitos com o Origin Shifting do Cesium, que altera o georef.height dinamicamente conforme a câmara se move.
        seaLevelEllipsoidHeight = SpillManager.spillPlaneHeight;
        isInitialized = true;

        Debug.Log($"[LockCamaraLeo] Limitador de câmara inicializado. Nível do mar absoluto: {seaLevelEllipsoidHeight:F2}m. Altura mínima permitida: {seaLevelEllipsoidHeight + minHeightAboveSea:F2}m.");
    }

    /// <summary>
    /// Atualiza dinamicamente a altura de corte do nível do mar.
    /// </summary>
    public void UpdateSeaLevelHeight(double newHeight)
    {
        seaLevelEllipsoidHeight = newHeight;
        isInitialized = true;
        Debug.Log($"[LockCamaraLeo] Altura do mar atualizada para: {seaLevelEllipsoidHeight:F2}m.");
    }

    /// <summary>
    /// Reseta as corrotinas e prepara o limitador para uma nova simulação (desbloqueando o rato).
    /// </summary>
    public void ResetHeightLimitAndLock()
    {
        isInitialized = false;
        UnlockCursor();
        StopAllCoroutines();
        StartCoroutine(InitializeHeightLimit());
    }

    private void LateUpdate()
    {
        // Apenas limita a altura se o sistema tiver capturado o nível do mar absoluto na inicialização
        if (!isInitialized || georef == null) return;

        // Converter a posição atual da câmara para ECEF e depois para longitude/latitude/altura
        double3 cameraPosDouble = new double3(transform.position.x, transform.position.y, transform.position.z);
        double3 ecefPos = georef.TransformUnityPositionToEarthCenteredEarthFixed(cameraPosDouble);
        double3 lonLatHeight = CesiumWgs84Ellipsoid.EarthCenteredEarthFixedToLongitudeLatitudeHeight(ecefPos);

        double absoluteMinHeight = seaLevelEllipsoidHeight + minHeightAboveSea;

        // Se a câmara tentar descer abaixo do limite elipsoidal absoluto, reposiciona
        if (lonLatHeight.z < absoluteMinHeight)
        {
            lonLatHeight.z = absoluteMinHeight;
            double3 clampedEcef = CesiumWgs84Ellipsoid.LongitudeLatitudeHeightToEarthCenteredEarthFixed(lonLatHeight);
            double3 clampedUnity = georef.TransformEarthCenteredEarthFixedPositionToUnity(clampedEcef);
            transform.position = new Vector3((float)clampedUnity.x, (float)clampedUnity.y, (float)clampedUnity.z);
        }
    }

    public void LockCursor()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        // Reativa os controlos de rotação e movimento do Cesium
        if (cesiumCam != null)
        {
            // Toggles movement to trigger the internal ResetSpeed() inside CesiumCameraController.
            // This prevents the camera from moving at space speed (millions of m/s) when transitioning back to water level.
            cesiumCam.enableMovement = false;
            cesiumCam.enableMovement = true;
            cesiumCam.enabled = true;
        }
    }

    public void UnlockCursor()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        // Desativa os controlos do Cesium. A câmara fica imóvel, mas o tempo (e as animações) continuam a rodar!
        if (cesiumCam != null)
        {
            cesiumCam.enabled = false;
        }
    }
}