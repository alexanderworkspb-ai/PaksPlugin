using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;

namespace PaksPlugin
{
    public class LayersToStringViewModel : MappingViewModel
    {
        private string _variable = "Var";
        public string Variable
        {
            get => _variable;
            set => SetProperty(ref _variable, value);
        }

        // 1. Меняем конкретные классы на абстрактные интерфейсы
        private readonly IParameterProvider _parameterProvider;
        private readonly IDataTransferLogic _transferLogic;

        // 2. В конструктор передаем интерфейсы
        public LayersToStringViewModel(IParameterProvider parameterProvider, IDataTransferLogic transferLogic)
        {
            _parameterProvider = parameterProvider;
            _transferLogic = transferLogic;

            WindowTitle = "Слои в строку";
            IsVariableSymbolVisible = Visibility.Visible;

            SourcePlaceholderText = "Выберите параметр слоя или его материала...";
            TargetPlaceholderText = "Выберите параметр конструкции...";

            // 3. Вызовы методов остаются теми же, но теперь ViewModel не знает, с чем именно работает
            AvailableSourceParameters = new ObservableCollection<string>(_parameterProvider.GetSourceParameters());
            AvailableTargetParameters = new ObservableCollection<string>(_parameterProvider.GetTargetParameters());

            Mappings.Add(new ParameterMappingViewModel());
        }

        protected override void OnApply()
        {
            var mappingsDict = Mappings.ToDictionary(
                m => m.SelectedSourceParameter,
                m => m.SelectedTargetParameter);

            // Упаковываем все настройки в один объект
            var options = new TransferOptions
            {
                Separator = this.Separator,
                Placeholder = this.Placeholder,
                Mappings = mappingsDict,
                Variable = this.Variable // Специфика слоев передается здесь
            };

            // Передаем один аргумент
            int updatedCount = _transferLogic.ApplyMappings(options);

            MessageBox.Show(
                $"Операция прошла успешно.\nЗаписано параметров: {updatedCount}",
                "MultiValueParameterUpdater",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        protected override Settings DeserializeSettings(string json)
        {
            return Newtonsoft.Json.JsonConvert.DeserializeObject<LayersToStringSettings>(json);
        }

        protected override Settings GetSettingsToSave()
        {
            var settings = new LayersToStringSettings
            {
                Separator = this.Separator,
                Placeholder = this.Placeholder,
                Variable = this.Variable,
                Mappings = this.Mappings.Select(m => new MappingData
                {
                    LayerParameter = m.SelectedSourceParameter,
                    CustomParameter = m.SelectedTargetParameter
                }).ToList()
            };
            return settings;
        }

        protected override void ApplyLoadedSettings(Settings settings)
        {
            base.ApplyLoadedSettings(settings);

            // Проверяем, действительно ли это настройки слоев
            if (settings is LayersToStringSettings layersSettings)
            {
                this.Variable = layersSettings.Variable;
            }
        }
    }
}

