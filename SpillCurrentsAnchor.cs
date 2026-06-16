using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using CesiumForUnity;
using Unity.Mathematics;

/// <summary>
/// Script de controlo para a camada visual de "Correntes Simplificadas".
/// Deve ser anexado ao GameObject do Particle System das correntes.
/// Garante que o sistema ganha e mantém o posicionamento georreferenciado e permite rodar o fluxo.
/// </summary>
[RequireComponent(typeof(ParticleSystem))]
public class SpillCurrentsAnchor : MonoBehaviour
{
    [Header("Configurações do Fluxo")]
    [Tooltip("Rotação do fluxo de partículas (em graus) em torno do eixo Y local (eixo Up do Cesium).")]
    public float currentDirectionAngle = 0.0f;

    [Tooltip("Offset vertical adicional (em metros) acima do nível da água para evitar Z-fighting.")]
    public float heightOffsetDelta = 0.2f;

    [Header("Referências")]
    [Tooltip("Referência ao SpillManager. Se nulo, será procurado automaticamente.")]
    public SpillManager spillManager;

    [Tooltip("Referência ao CesiumGeoreference. Se nulo, será procurado automaticamente.")]
    public CesiumGeoreference cesiumGeoreference;

    private CesiumGlobeAnchor globeAnchor;
    private ParticleSystem particleSys;


    private void Awake()
    {
        particleSys = GetComponent<ParticleSystem>();
        
        // 1. Garantir que o componente CesiumGlobeAnchor existe
        globeAnchor = GetComponent<CesiumGlobeAnchor>();
        if (globeAnchor == null)
        {
            globeAnchor = gameObject.AddComponent<CesiumGlobeAnchor>();
        }
    }

    private void Start()
    {
        // 2. Tentar encontrar as referências necessárias na cena se não atribuídas
        if (spillManager == null)
        {
            spillManager = FindObjectOfType<SpillManager>();
        }

        if (cesiumGeoreference == null)
        {
            cesiumGeoreference = FindObjectOfType<CesiumGeoreference>();
        }

        // A REGRA DE OURO DO CESIUM:
        // O objeto deve ser filho de um CesiumGeoreference antes de adicionar/atualizar o CesiumGlobeAnchor
        if (cesiumGeoreference != null && transform.parent != cesiumGeoreference.transform)
        {
            transform.SetParent(cesiumGeoreference.transform, true);
        }

        // 3. Iniciar o processo de geolocalização com base na mancha de óleo
        StartCoroutine(InitializePositionRoutine());
    }

    private void Update()
    {
        // Mantém a rotação atualizada em Play Mode caso o utilizador ajuste no Inspector
        ApplyRotation();
    }

    private void OnValidate()
    {
        // Permite visualizar o ajuste de rotação no Scene View do Editor em tempo real
        ApplyRotation();
    }

    /// <summary>
    /// Corrotina que aguarda o carregamento dos dados e posiciona o sistema de partículas.
    /// </summary>
    private IEnumerator InitializePositionRoutine()
    {
        // Aguardar até que o georeference esteja disponível
        while (cesiumGeoreference == null)
        {
            cesiumGeoreference = FindObjectOfType<CesiumGeoreference>();
            yield return null;
        }

        // Aguardar até que a primeira mancha de óleo seja instanciada pelo SpillManager.
        // Isso garante que o SpillManager já concluiu o cálculo de altura e posicionou a origem do Georeference.
        while (FindObjectOfType<SpillPolygonRenderer>() == null)
        {
            yield return null;
        }

        // Ler as coordenadas geográficas diretamente da origem do CesiumGeoreference.
        // Como o SpillManager define a origem do Georeference no centro inicial do derrame (e na altura correta da água),
        // estas coordenadas representam exatamente o centro inicial do derrame.
        double avgLat = cesiumGeoreference.latitude;
        double avgLon = cesiumGeoreference.longitude;
        double finalHeight = cesiumGeoreference.height + heightOffsetDelta;

        // Aplicar as coordenadas geográficas ao Globe Anchor das partículas
        if (globeAnchor != null)
        {
            // O CesiumGlobeAnchor recebe (Longitude, Latitude, Height)
            globeAnchor.longitudeLatitudeHeight = new double3(avgLon, avgLat, finalHeight);
            Debug.Log($"[SpillCurrentsAnchor] Correntes posicionadas com sucesso! Lat: {avgLat:F6}, Lon: {avgLon:F6}, Altura: {finalHeight:F2}m (Offset Delta: +{heightOffsetDelta}m).");
        }

        // Garantir que o Particle System está ativo e a reproduzir
        if (particleSys != null)
        {
            particleSys.Play();
        }

        ApplyRotation();
    }

    /// <summary>
    /// Atualiza dinamicamente a posição geográfica do sistema de partículas com base no georeference atual.
    /// </summary>
    public void UpdatePosition()
    {
        if (cesiumGeoreference == null)
        {
            cesiumGeoreference = FindObjectOfType<CesiumGeoreference>();
        }

        if (globeAnchor == null)
        {
            globeAnchor = GetComponent<CesiumGlobeAnchor>() ?? gameObject.AddComponent<CesiumGlobeAnchor>();
        }

        if (cesiumGeoreference != null && globeAnchor != null)
        {
            double avgLat = cesiumGeoreference.latitude;
            double avgLon = cesiumGeoreference.longitude;
            double finalHeight = cesiumGeoreference.height + heightOffsetDelta;
            globeAnchor.longitudeLatitudeHeight = new double3(avgLon, avgLat, finalHeight);
            ApplyRotation();
            if (particleSys != null && !particleSys.isPlaying)
            {
                particleSys.Play();
            }
            Debug.Log($"[SpillCurrentsAnchor] Correntes reposicionadas! Lat: {avgLat:F6}, Lon: {avgLon:F6}, Altura: {finalHeight:F2}m.");
        }
    }

    /// <summary>
    /// Aplica a rotação no eixo Y local (eixo de Up do CesiumGlobeAnchor).
    /// </summary>
    private void ApplyRotation()
    {
        transform.localRotation = Quaternion.Euler(0f, currentDirectionAngle, 0f);
    }
}
