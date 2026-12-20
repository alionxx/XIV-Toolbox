using System;
using System.IO;
using Dalamud.Configuration;

namespace McdfSnapshot;

[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 0;

    public string OutputFolder { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "MCDF Snapshots");

    public float MaxDistance { get; set; } = 50f;

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
