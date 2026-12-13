using System;
using System.IO;
using Autodesk.Revit.DB;

namespace PaksPlugin
{
    public static class SettingsStorageService
    {
        // Добавили параметр toolName
        private static string GetFilePath(Document doc, string toolName)
        {
            string appDataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "PaksPlugin",
                "MultiValueParameterUpdater");

            if (!Directory.Exists(appDataFolder))
            {
                Directory.CreateDirectory(appDataFolder);
            }

            string safeDocTitle = string.Join("_", doc.Title.Split(Path.GetInvalidFileNameChars()));

            // Теперь имя файла зависит от конкретного инструмента: "Layers_Settings_Project1.json"
            return Path.Combine(appDataFolder, $"{toolName}_Settings_{safeDocTitle}.json");
        }

        // Прокидываем toolName при сохранении
        public static void SaveSettings(Document doc, string toolName, string jsonSettings)
        {
            File.WriteAllText(GetFilePath(doc, toolName), jsonSettings);
        }

        // Прокидываем toolName при загрузке
        public static string LoadSettings(Document doc, string toolName)
        {
            string path = GetFilePath(doc, toolName);
            if (File.Exists(path))
            {
                return File.ReadAllText(path);
            }
            return null;
        }
    }
}



