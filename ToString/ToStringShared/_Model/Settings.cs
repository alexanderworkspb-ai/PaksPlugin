using System.Collections.Generic;

namespace PaksPlugin
{
    // Базовая модель только с общими свойствами
    public class Settings
    {
        public string Separator { get; set; }
        public string Placeholder { get; set; }
        public List<MappingData> Mappings { get; set; } = new List<MappingData>();
    }

    public class MappingData
    {
        public string LayerParameter { get; set; }
        public string CustomParameter { get; set; }
    }
}


