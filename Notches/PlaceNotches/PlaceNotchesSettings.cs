using Newtonsoft.Json;
using System;
using System.IO;
using System.Diagnostics;

namespace PaksPlugin
{
    public class PlaceNotchesSettings
    {
        public string WallNotchFamily { get; set; }
        public string ColumnNotchFamily { get; set; }
        public string VerticalStructureNotchFamily { get; set; }
        public string HorizontalStructureNotchFamilySection { get; set; }

        public bool PlaceOnWalls { get; set; } = true;
        public bool PlaceOnColumns { get; set; } = true;
        public double MinSegmentLengthPlan { get; set; } = 1000.0;
        public double MergeDistancePlan { get; set; } = 700.0;

        public bool PlaceOnVerticalStructures { get; set; } = true;
        public bool PlaceOnHorizontalStructures { get; set; } = true;
        public double MinSegmentLengthSection { get; set; } = 1000.0;
        public double MergeDistanceSection { get; set; } = 700.0;

        private static string GetSettingsFilePath()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string folderPath = Path.Combine(appData, "PaksPlugin", "PlaceNotches");
            if (!Directory.Exists(folderPath))
            {
                Directory.CreateDirectory(folderPath);
            }
            return Path.Combine(folderPath, "settings.json");
        }

        public static PlaceNotchesSettings Load()
        {
            string filePath = GetSettingsFilePath();
            if (File.Exists(filePath))
            {
                try
                {
                    string json = File.ReadAllText(filePath);
                    return JsonConvert.DeserializeObject<PlaceNotchesSettings>(json) ?? new PlaceNotchesSettings();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Ошибка при чтении настроек: {ex.Message}");
                    return new PlaceNotchesSettings();
                }
            }
            return new PlaceNotchesSettings();
        }

        public void Save()
        {
            try
            {
                string json = JsonConvert.SerializeObject(this, Formatting.Indented);
                File.WriteAllText(GetSettingsFilePath(), json);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Ошибка при сохранении настроек: {ex.Message}");
            }
        }
    }
}


