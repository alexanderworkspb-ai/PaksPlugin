using System;
using System.IO;
using System.Xml.Serialization;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using System.Diagnostics;

namespace PaksPlugin
{
    public class FinishingSettings
    {
        public bool GenerateFloor { get; set; } = true;
        public bool GenerateWall { get; set; } = true;
        public bool GenerateCeiling { get; set; } = true;

        public string FloorParam { get; set; }
        public string WallParam { get; set; }
        public string CeilingParam { get; set; }
        public string TargetParam { get; set; }

        public bool FloorBounding { get; set; } = false;
        public bool WallBounding { get; set; } = false;
        public bool CeilingBounding { get; set; } = false;
        public bool JoinWalls { get; set; } = false;
    }

    public static class SettingsManager
    {
        private static string GetSettingsFilePath()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string folder = Path.Combine(appData, "PaksPlugin");
            if (!Directory.Exists(folder)) Directory.CreateDirectory(folder);
            return Path.Combine(folder, "FinishingSettings.xml");
        }

        public static void Save(FinishingSettings settings)
        {
            try
            {
                XmlSerializer serializer = new XmlSerializer(typeof(FinishingSettings));
                using (StreamWriter writer = new StreamWriter(GetSettingsFilePath()))
                {
                    serializer.Serialize(writer, settings);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Ошибка сохранения настроек: {ex.Message}");
            }
        }

        public static FinishingSettings Load()
        {
            try
            {
                string path = GetSettingsFilePath();
                if (File.Exists(path))
                {
                    XmlSerializer serializer = new XmlSerializer(typeof(FinishingSettings));
                    using (StreamReader reader = new StreamReader(path))
                    {
                        return (FinishingSettings)serializer.Deserialize(reader);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Ошибка загрузки настроек: {ex.Message}");
            }
            return new FinishingSettings();
        }
    }

    public class GenerationReport
    {
        public int FloorsCreated { get; set; }
        public int CeilingsCreated { get; set; }
        public int WallsCreated { get; set; }
        public List<string> Errors { get; set; } = new List<string>();
    }

    public class FinishingCache
    {
        public Dictionary<string, FloorType> FloorTypes { get; }
        public Dictionary<string, CeilingType> CeilingTypes { get; }
        public Dictionary<string, WallType> WallTypes { get; }

        public FinishingCache(Document doc)
        {
            FloorTypes = new FilteredElementCollector(doc).OfClass(typeof(FloorType))
                .Cast<FloorType>().GroupBy(x => x.Name).ToDictionary(g => g.Key, g => g.First());

            CeilingTypes = new FilteredElementCollector(doc).OfClass(typeof(CeilingType))
                .Cast<CeilingType>().GroupBy(x => x.Name).ToDictionary(g => g.Key, g => g.First());

            WallTypes = new FilteredElementCollector(doc).OfClass(typeof(WallType))
                .Cast<WallType>().GroupBy(x => x.Name).ToDictionary(g => g.Key, g => g.First());
        }
    }
}
