using System;
using System.IO;
using Newtonsoft.Json;

namespace PaksPlugin
{
    /// <summary>
    /// Универсальный менеджер для сохранения и загрузки настроек в формате JSON.
    /// </summary>
    /// <typeparam name="T">Класс настроек конкретного плагина (должен иметь конструктор по умолчанию)</typeparam>
    public class PaksPluginSettingsManager<T> where T : class, new()
    {
        private readonly string _filePath;

        /// <summary>
        /// Инициализирует менеджер настроек.
        /// </summary>

        /// <param name="fileName">Имя файла (по умолчанию settings.json)</param>
        
        public PaksPluginSettingsManager(string fileName)
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string directory = Path.Combine(appData, "PaksPlugin");

            if (!Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            _filePath = Path.Combine(directory, fileName);
        }

        /// <summary>
        /// Загружает настройки из JSON. Если файла нет или он поврежден, возвращает настройки по умолчанию.
        /// </summary>
        public T Load()
        {
            if (!File.Exists(_filePath))
            {
                return new T();
            }

            try
            {
                string json = File.ReadAllText(_filePath);
                // Для Newtonsoft используем JsonConvert.DeserializeObject
                return JsonConvert.DeserializeObject<T>(json) ?? new T();
            }
            catch
            {
                // При ошибке чтения возвращаем дефолтные
                return new T();
            }
        }

        /// <summary>
        /// Сохраняет текущие настройки в JSON-файл.
        /// </summary>
        public void Save(T settings)
        {
            try
            {
                // Для Newtonsoft красивый вывод задается через Formatting.Indented
                string json = JsonConvert.SerializeObject(settings, Formatting.Indented);
                File.WriteAllText(_filePath, json);
            }
            catch (Exception ex)
            {
                throw new IOException($"Не удалось сохранить настройки по пути {_filePath}", ex);
            }
        }
    }
}

