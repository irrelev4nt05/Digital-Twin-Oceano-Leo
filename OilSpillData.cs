using System;

[Serializable]
public class ActorEntry
{
    // Deixamos o polygon como string para processar as coordenadas manualmente,
    // já que o Unity não lê arrays de arrays nativamente com JsonUtility.
    public string polygon; 
}

[Serializable]
public class SpillEntry
{
    public string id; // UUID é string
    public string timestamp;
    public ActorEntry[] actor;
}

[Serializable]
public class SpillData
{
    // O nome TEM de ser "spill" para bater com o teu JSON
    public SpillEntry[] spill;
}