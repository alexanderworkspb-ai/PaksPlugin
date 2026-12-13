using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Newtonsoft.Json;
using System.Linq;

namespace PaksPlugin
{
    [Transaction(TransactionMode.Manual)]
    public class LayersToStringCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIApplication uiapp = commandData.Application;
            Document doc = uiapp.ActiveUIDocument.Document;

            // Инициализация сервисов Model
            var paramService = new LayerParameterCollector(doc);
            var transferLogic = new LayerParameterTransferLogic(uiapp.ActiveUIDocument);

            // Инициализация ViewModel
            var viewModel = new LayersToStringViewModel(paramService, transferLogic);

            // ЗАГРУЗКА НАСТРОЕК (ДО ОТКРЫТИЯ ОКНА)
            string savedJson = SettingsStorageService.LoadSettings(doc, "LayersToString");
            if (!string.IsNullOrEmpty(savedJson))
            {
                var settings = JsonConvert.DeserializeObject<LayersToStringSettings>(savedJson);
                viewModel.LoadSettings(settings, false);
            }
            // Инициализация и вызов View (окна WPF)
            var window = new ToStringWindow { DataContext = viewModel };

            // Вызов окна как модального (блокирует Revit до закрытия окна настроек)
            window.ShowDialog();

            // АВТОСОХРАНЕНИЕ НАСТРОЕК (СРАЗУ ПОСЛЕ ЗАКРЫТИЯ ОКНА)
            var currentSettings = new LayersToStringSettings
            {
                Separator = viewModel.Separator,
                Placeholder = viewModel.Placeholder,
                Variable = viewModel.Variable,
                Mappings = viewModel.Mappings.Select(m => new MappingData
                {
                    LayerParameter = m.SelectedSourceParameter,
                    CustomParameter = m.SelectedTargetParameter
                }).ToList()
            };

            string jsonToSave = JsonConvert.SerializeObject(currentSettings, Formatting.Indented);

            // вызываем метод сохранения
            SettingsStorageService.SaveSettings(doc, "LayersToString", jsonToSave);

            return Result.Succeeded;

        }
    }
}

