using UnityEngine;

/// <summary>
/// Ajusta dinamicamente a escala do GameObject para manter um tamanho visual consistente
/// independentemente da distância à câmara (útil em ambientes maciços como o Cesium).
/// </summary>
public class MarkerScaler : MonoBehaviour
{
    [Tooltip("Multiplicador base do tamanho do marcador.")]
    public float scaleMultiplier = 0.05f;

    [Tooltip("Tamanho mínimo para evitar que desapareça quando muito perto.")]
    public float minScale = 1.0f;

    [Tooltip("Tamanho máximo para evitar que o marcador cresça indefinidamente quando muito longe.")]
    public float maxScale = 250.0f;

    private Camera mainCamera;

    private void Start()
    {
        mainCamera = Camera.main;
    }

    private void Update()
    {
        if (mainCamera == null) return;

        // Calcular a distância real entre a câmara e este objeto
        float distance = Vector3.Distance(transform.position, mainCamera.transform.position);

        // O tamanho base será proporcional à distância
        float dynamicScale = distance * scaleMultiplier;

        // Garantir que a escala fica contida dentro do intervalo [minScale, maxScale]
        dynamicScale = Mathf.Clamp(dynamicScale, minScale, maxScale);

        // Aplicar a escala ao Transform (Uniforme nos 3 eixos)
        transform.localScale = new Vector3(dynamicScale, dynamicScale, dynamicScale);
    }
}
