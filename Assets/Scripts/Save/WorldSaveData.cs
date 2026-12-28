using System;
using System.Collections.Generic;

// Plain data that gets written to JSON. No Unity objects, no network types.
[Serializable]
public class WorldSaveData
{
    public int version = 1;
    public int worldMinutes;
    public List<PlotSaveData> plots = new();
}

[Serializable]
public class PlotSaveData
{
    public int x;
    public int y;
    public PlotState state;
    public string cropId;
    public int daysGrown;
    public bool watered;
}
