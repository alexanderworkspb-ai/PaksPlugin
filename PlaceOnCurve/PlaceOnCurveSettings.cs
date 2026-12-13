using System;
using System.IO;
using System.Xml.Serialization;

namespace PaksPlugin
{
    public class PlaceOnCurveSettings
    {
        // Переменные, которые мы хотим сохранять
        public string LastSelectedSymbolName { get; set; } = "";
        public double LastStepValueMm { get; set; } = 1000;
        public string LastGroupName { get; set; } = "Моя группа"; // Новое поле для сохранения имени группы

        // Путь к файлу сохранения
        private static string GetSettingsFilePath()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            // Создаем папку вашего плагина
            string folder = Path.Combine(appData, "BIM_Plugins", "PlaceAnnotations");

            if (!Directory.Exists(folder))
                Directory.CreateDirectory(folder);

            return Path.Combine(folder, "settings.xml");
        }

        // Метод загрузки настроек
        public static PlaceOnCurveSettings Load()
        {
            try
            {
                string path = GetSettingsFilePath();
                if (File.Exists(path))
                {
                    XmlSerializer serializer = new XmlSerializer(typeof(PlaceOnCurveSettings));
                    using (FileStream fs = new FileStream(path, FileMode.Open))
                    {
                        return (PlaceOnCurveSettings)serializer.Deserialize(fs);
                    }
                }
            }
            catch
            {
                // Если файл поврежден или заблокирован, просто игнорируем ошибку
            }
            // Если файла нет или ошибка, возвращаем настройки по умолчанию
            return new PlaceOnCurveSettings();
        }

        // Метод сохранения настроек
        public void Save()
        {
            try
            {
                string path = GetSettingsFilePath();
                XmlSerializer serializer = new XmlSerializer(typeof(PlaceOnCurveSettings));
                using (FileStream fs = new FileStream(path, FileMode.Create))
                {
                    serializer.Serialize(fs, this);
                }
            }
            catch
            {
                // Игнорируем ошибки записи (например, нет прав доступа)
            }
        }
    }
}

