using UnityEngine;
using System.Collections.Generic;
using Newtonsoft.Json;

public class SpillLoader : MonoBehaviour
{
    [Tooltip("Ficheiro JSON por defeito (para testes rápidos no Editor). Opcional.")]
    public TextAsset jsonFile;

    [System.Serializable]
    public class OilSpillData {
        public List<Vector2> points = new List<Vector2>();
        public Color color = Color.black;
    }

    private class JsonRoot { public List<SpillEntry> spill; }
    private class SpillEntry { public List<Actor> actor; }
    private class Actor {
        public string type;
        public string color;
        public List<List<double>> polygon;
    }

    private JsonRoot cachedData;
    private string rawJsonText = "";

    void Awake() 
    {
        if (jsonFile != null) 
        {
            rawJsonText = jsonFile.text;
            cachedData = JsonConvert.DeserializeObject<JsonRoot>(rawJsonText);
        }
    }

    /// <summary>
    /// Lê e carrega os dados de um ficheiro JSON a partir de um caminho absoluto no disco.
    /// </summary>
    public bool LoadJsonFromFile(string filePath)
    {
        try
        {
            if (System.IO.File.Exists(filePath))
            {
                string text = System.IO.File.ReadAllText(filePath);
                JsonRoot parsed = JsonConvert.DeserializeObject<JsonRoot>(text);
                if (parsed != null && parsed.spill != null)
                {
                    rawJsonText = text;
                    cachedData = parsed;
                    return true;
                }
            }
        }
        catch (System.Exception e)
        {
            Debug.LogError($"[SpillLoader] Erro ao carregar ficheiro de {filePath}: {e.Message}");
        }
        return false;
    }

    /// <summary>
    /// Retorna o texto bruto do JSON atualmente carregado.
    /// </summary>
    public string GetJsonText()
    {
        return rawJsonText;
    }

    /// <summary>
    /// Retorna o número total de passos de simulação (timestamps) carregados.
    /// </summary>
    public int GetTotalSteps()
    {
        return cachedData != null && cachedData.spill != null ? cachedData.spill.Count : 0;
    }

    public List<OilSpillData> GetSpillsFromTimestamp(int index) 
    {
        List<OilSpillData> results = new List<OilSpillData>();
        if (cachedData == null || index >= cachedData.spill.Count) return results;

        foreach (var actor in cachedData.spill[index].actor) 
        {
            if (actor.type == "oil" && actor.polygon != null && actor.polygon.Count > 2) 
            {
                OilSpillData data = new OilSpillData();
                ColorUtility.TryParseHtmlString(actor.color, out data.color);
                foreach (var pt in actor.polygon) 
                {
                    if (pt.Count >= 2) data.points.Add(new Vector2((float)pt[1], (float)pt[0]));
                }
                results.Add(data);
            }
        }
        return results;
    }
}