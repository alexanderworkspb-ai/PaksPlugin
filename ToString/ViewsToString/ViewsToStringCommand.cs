using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Newtonsoft.Json;
using System.Linq;

namespace PaksPlugin
{
    [Transaction(TransactionMode.Manual)]
    public class ViewsToStringCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIDocument uidoc = commandData.Application.ActiveUIDocument;
            Document doc = uidoc.Document;

            // Инициализация сервисов через интерфейсы
            var provider = new ViewParameterCollector(doc);
            var logic = new ViewParameterTransferLogic(uidoc);

            // Передаем их во ViewModel
            var viewModel = new ViewsToStringViewModel(provider, logic);

            // ЗАГРУЗКА НАСТРОЕК
            string savedJson = SettingsStorageService.LoadSettings(doc, "ViewsToString");
            if (!string.IsNullOrEmpty(savedJson))
            {
                var settings = JsonConvert.DeserializeObject<Settings>(savedJson);
                viewModel.LoadSettings(settings, false);
            }

            // Запускаем окно
            var window = new ToStringWindow { DataContext = viewModel };
            viewModel.CloseWindowAction = window.Close;
            window.ShowDialog();

            // СОХРАНЕНИЕ НАСТРОЕК ПОСЛЕ ЗАКРЫТИЯ
            var currentSettings = new Settings
            {
                Separator = viewModel.Separator,
                Placeholder = viewModel.Placeholder,
                Mappings = viewModel.Mappings.Select(m => new MappingData
                {
                    LayerParameter = m.SelectedSourceParameter,
                    CustomParameter = m.SelectedTargetParameter
                }).ToList()
            };

            SettingsStorageService.SaveSettings(doc, "ViewsToString", JsonConvert.SerializeObject(currentSettings, Formatting.Indented));

            return Result.Succeeded;
        }
    }
}
