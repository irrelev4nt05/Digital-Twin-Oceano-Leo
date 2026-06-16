using UnityEngine;
using CesiumForUnity;
using Unity.Mathematics;

/// <summary>
/// Componente que garante que um GameObject georreferenciado (com CesiumGlobeAnchor)
/// se mantém colado à superfície do Cesium (terreno ou mar), acompanhando as alterações
/// dinâmicas de colisão (hitboxes) causadas pelo carregamento de diferentes níveis de detalhe (LoD).
/// </summary>
[RequireComponent(typeof(CesiumGlobeAnchor))]
public class SurfaceSnapper : MonoBehaviour
{
    private CesiumGlobeAnchor globeAnchor;
    private CesiumGeoreference georeference;
    
    [Tooltip("Intervalo de tempo (em segundos) entre verificações de altura.")]
    public float checkInterval = 0.2f;
    private float timer = 0f;

    void Start()
    {
        globeAnchor = GetComponent<CesiumGlobeAnchor>();
        georeference = FindObjectOfType<CesiumGeoreference>();
        
        // Executa um snap imediato no início
        SnapToSurface();
    }

    void Update()
    {
        timer += Time.deltaTime;
        if (timer >= checkInterval)
        {
            timer = 0f;
            SnapToSurface();
        }
    }

    public void SnapToSurface()
    {
        if (globeAnchor == null || georeference == null) return;

        // Ler a longitude/latitude atual
        double3 lonLatHeight = globeAnchor.longitudeLatitudeHeight;

        // Fazer raycast vertical de cima para baixo. Começamos 500m acima da última posição conhecida
        double3 ecefStart = CesiumWgs84Ellipsoid.LongitudeLatitudeHeightToEarthCenteredEarthFixed(new double3(lonLatHeight.x, lonLatHeight.y, lonLatHeight.z + 500.0));
        double3 unityStartDouble = georeference.TransformEarthCenteredEarthFixedPositionToUnity(ecefStart);
        Vector3 origin = new Vector3((float)unityStartDouble.x, (float)unityStartDouble.y, (float)unityStartDouble.z);

        // RaycastAll para obter todos os impactos
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, 1000f);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (var hit in hits)
        {
            GameObject hitObj = hit.collider.gameObject;

            // Ignorar a câmara, controladores, ou o player rig (pai)
            if (hitObj.name.Contains("Camera") || hitObj.name.Contains("Controller") || hitObj.name.Contains("MainCamera") || hitObj.name.ToLower().Contains("player"))
                continue;

            // Ignorar este próprio objeto e filhos
            if (hitObj == gameObject || hitObj.transform.IsChildOf(transform))
                continue;

            // Ignorar outros marcadores e linhas de medição para evitar colidir neles
            string nameLower = hitObj.name.ToLower();
            if (nameLower.Contains("marker") || nameLower.Contains("flag") || nameLower.Contains("measure") || nameLower.Contains("line"))
                continue;

            // Converter o hit.point para ECEF e obter a altura elipsoidal
            double3 hitEcef = georeference.TransformUnityPositionToEarthCenteredEarthFixed(new double3(hit.point.x, hit.point.y, hit.point.z));
            double detectedHeight = CesiumWgs84Ellipsoid.EarthCenteredEarthFixedToLongitudeLatitudeHeight(hitEcef).z;

            // Atualizar a altura elipsoidal na âncora geográfica
            globeAnchor.longitudeLatitudeHeight = new double3(lonLatHeight.x, lonLatHeight.y, detectedHeight);
            break;
        }
    }
}
