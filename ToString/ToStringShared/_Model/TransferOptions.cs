using System.Collections.Generic;

namespace PaksPlugin
{
    public class TransferOptions
    {
        // Общие свойства для всех проектов
        public string Separator { get; set; }
        public string Placeholder { get; set; }
        public Dictionary<string, string> Mappings { get; set; }

        // Специфичные свойства (будут заполняться только там, где нужно)
        public string Variable { get; set; } // Только для LayersToString

        // В будущем сюда можно добавить свойства для ViewsToString:
        // public List<ViewSheet> SheetsToProcess { get; set; } 
    }
}
