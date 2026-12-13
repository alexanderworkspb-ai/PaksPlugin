using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;

namespace PaksPlugin
{
    public class ViewsToStringViewModel : MappingViewModel
    {
        public Action CloseWindowAction { get; set; }

        // Внедряем интерфейсы (Dependency Injection)
        private readonly IParameterProvider _parameterProvider;
        private readonly IDataTransferLogic _transferLogic;

        public ViewsToStringViewModel(IParameterProvider parameterProvider, IDataTransferLogic transferLogic)
        {
            _parameterProvider = parameterProvider;
            _transferLogic = transferLogic;

            Separator = ", ";
            WindowTitle = "Виды в строку";
            IsVariableSymbolVisible = Visibility.Collapsed;

            SourcePlaceholderText = "Выберите параметр вида...";
            TargetPlaceholderText = "Выберите параметр листа...";

            // Заполняем списки через интерфейс
            AvailableSourceParameters = new ObservableCollection<string>(_parameterProvider.GetSourceParameters());
            AvailableTargetParameters = new ObservableCollection<string>(_parameterProvider.GetTargetParameters());

            Mappings.Add(new ParameterMappingViewModel());
        }

        protected override void OnApply()
        {
            var mappingsDict = Mappings.ToDictionary(
                m => m.SelectedSourceParameter,
                m => m.SelectedTargetParameter);

            var options = new TransferOptions
            {
                Separator = this.Separator,
                Placeholder = this.Placeholder,
                Mappings = mappingsDict
                // Variable здесь не нужен, он останется null
            };

            // Вызываем логику. TaskDialog всплывет поверх окна настроек.
            int updatedCount = _transferLogic.ApplyMappings(options);

            // Если обновили хотя бы один параметр, показываем сообщение и закрываем окно
            if (updatedCount > 0)
            {
                MessageBox.Show(
                    $"Операция прошла успешно.\nОбновлено параметров: {updatedCount}",
                    "MultiValueParameterUpdater",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);

                CloseWindowAction?.Invoke();
            }
        }
    }
}

