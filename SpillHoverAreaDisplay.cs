using UnityEngine;
using TMPro;
using UnityEngine.EventSystems;

/// <summary>
/// Deteta se o cursor do rato está por cima de uma mancha de óleo (SpillPolygonRenderer)
/// e exibe a sua área individual em tempo real num componente TextMeshPro do Canvas.
/// </summary>
public class SpillHoverAreaDisplay : MonoBehaviour
{
    [Header("Referências de UI")]
    [Tooltip("O componente de texto TextMeshPro no Canvas onde será exibida a área.")]
    public TextMeshProUGUI areaHoverText;

    [Header("Configurações do Texto")]
    [Tooltip("Texto antes da área formatada.")]
    public string prefix = "Área da Mancha: ";
    [Tooltip("Texto depois da área formatada.")]
    public string suffix = " km²";

    [Header("Configuração de Física")]
    [Tooltip("Filtro de Layer para otimizar o Raycast (opcional).")]
    public LayerMask spillLayerMask = Physics.DefaultRaycastLayers;

    [Tooltip("Distância máxima do Raycast.")]
    public float maxRayDistance = 100000f;

    private Camera mainCamera;

    void Start()
    {
        // Tenta obter a câmara principal
        mainCamera = Camera.main;

        // Limpa o texto no início
        if (areaHoverText != null)
        {
            areaHoverText.text = "";
        }
    }

    void Update()
    {
        if (areaHoverText == null) return;

        if (mainCamera == null)
        {
            mainCamera = Camera.main;
            if (mainCamera == null) return;
        }

        // 1. Ignorar se o rato estiver sobre algum elemento de UI (janelas, botões, etc.)
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
        {
            // Opcional: Descomenta se achares que a UI está a bloquear
            // Debug.Log("[SpillHover] Rato ignorado por estar em cima da UI.");
            areaHoverText.text = "";
            return;
        }

        // 2. Disparar o RaycastAll a partir da posição do rato
        Ray ray = mainCamera.ScreenPointToRay(Input.mousePosition);
        RaycastHit[] hits = Physics.RaycastAll(ray, maxRayDistance, spillLayerMask);

        // Ordenar os hits por distância (do mais próximo da câmara para o mais afastado)
        System.Array.Sort(hits, (x, y) => x.distance.CompareTo(y.distance));

        foreach (var hit in hits)
        {
            // Opcional: Log para sabermos com o que colidimos
            // Debug.Log("[SpillHover] RaycastAll colidiu com: " + hit.collider.gameObject.name + " (Layer: " + LayerMask.LayerToName(hit.collider.gameObject.layer) + ")");

            // 3. Verificar se algum dos objetos atingidos tem o renderizador da mancha
            SpillPolygonRenderer spillRenderer = hit.collider.GetComponent<SpillPolygonRenderer>();
            if (spillRenderer != null)
            {
                // Obter a área em metros quadrados
                float areaM2 = spillRenderer.GetCurrentArea();
                
                // Converter para quilómetros quadrados (1 km² = 1.000.000 m²)
                float areaKm2 = areaM2 / 1000000f;

                // Atualizar o texto da UI
                areaHoverText.text = $"{prefix}{areaKm2:F2}{suffix}";
                return;
            }

            // Verificar se é uma zona protegida/sensível
            SpillSensitiveZone sensitiveZone = hit.collider.GetComponent<SpillSensitiveZone>();
            if (sensitiveZone != null)
            {
                float areaM2 = sensitiveZone.GetCurrentArea();
                float areaKm2 = areaM2 / 1000000f;
                // Exibir a área da zona sensível
                areaHoverText.text = $"Área da Zona ({sensitiveZone.zoneName}): {areaKm2:F2}{suffix}";
                return;
            }
        }

        // 4. Se o raio não atingiu nada, limpa o texto
        areaHoverText.text = "";
    }
}
