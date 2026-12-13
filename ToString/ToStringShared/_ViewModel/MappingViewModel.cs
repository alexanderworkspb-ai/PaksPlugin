using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using Newtonsoft.Json;

namespace PaksPlugin
{
    public abstract class MappingViewModel : ViewModel
    {
        private string _separator = ";";
        public string Separator
        {
            get => _separator;
            set => SetProperty(ref _separator, value);
        }

        private string _placeholder = "-";
        public string Placeholder
        {
            get => _placeholder;
            set => SetProperty(ref _placeholder, value);
        }

        private string _errorMessage;
        public string ErrorMessage
        {
            get => _errorMessage;
            set => SetProperty(ref _errorMessage, value);
        }

        private string _windowTitle;
        public string WindowTitle
        {
            get => _windowTitle;
            set => SetProperty(ref _windowTitle, value);
        }

        private Visibility _isVariableSymbolVisible = Visibility.Visible;
        public Visibility IsVariableSymbolVisible
        {
            get => _isVariableSymbolVisible;
            set => SetProperty(ref _isVariableSymbolVisible, value);
        }

        private string _sourcePlaceholderText;
        public string SourcePlaceholderText
        {
            get => _sourcePlaceholderText;
            set => SetProperty(ref _sourcePlaceholderText, value);
        }

        private string _targetPlaceholderText;
        public string TargetPlaceholderText
        {
            get => _targetPlaceholderText;
            set => SetProperty(ref _targetPlaceholderText, value);
        }

        public ObservableCollection<ParameterMappingViewModel> Mappings { get; set; } = new ObservableCollection<ParameterMappingViewModel>();
        public ObservableCollection<string> AvailableSourceParameters { get; set; } = new ObservableCollection<string>();
        public ObservableCollection<string> AvailableTargetParameters { get; set; } = new ObservableCollection<string>();

        public ICommand AddMappingCommand { get; }
        public ICommand RemoveMappingCommand { get; }
        public ICommand ClearMappingsCommand { get; }
        public ICommand ApplyCommand { get; }
        public ICommand SaveCommand { get; }
        public ICommand LoadCommand { get; }

        protected MappingViewModel()
        {
            AddMappingCommand = new RelayCommand(_ => Mappings.Add(new ParameterMappingViewModel()), _ => Mappings.LastOrDefault()?.IsFullySelected == true);
            RemoveMappingCommand = new RelayCommand(_ => Mappings.Remove(Mappings.Last()), _ => Mappings.Count > 1);
            ClearMappingsCommand = new RelayCommand(_ => { Mappings.Clear(); Mappings.Add(new ParameterMappingViewModel()); });
            ApplyCommand = new RelayCommand(_ => OnApply(), _ => CanApply());
            SaveCommand = new RelayCommand(_ => ExecuteSave(), _ => Mappings != null && Mappings.Any() && Mappings.All(m => m.IsFullySelected));
            LoadCommand = new RelayCommand(_ => ExecuteLoad());
        }

        // Абстрактный метод, который будет по-разному работать в Слоях и Видах
        protected abstract void OnApply();

        // Виртуальные методы для настройки JSON под конкретный проект
        protected virtual Settings GetSettingsToSave()
        {
            return new Settings
            {
                Separator = this.Separator,
                Placeholder = this.Placeholder,
                Mappings = this.Mappings.Select(m => new MappingData
                {
                    LayerParameter = m.SelectedSourceParameter,
                    CustomParameter = m.SelectedTargetParameter
                }).ToList()
            };
        }

        protected virtual void ApplyLoadedSettings(Settings settings)
        {
            this.Separator = settings.Separator;
            this.Placeholder = settings.Placeholder;
        }
        protected virtual Settings DeserializeSettings(string json)
        {
            return JsonConvert.DeserializeObject<Settings>(json);
        }

        private bool CanApply()
        {
            List<string> errors = new List<string>();
            var selectedTargets = Mappings.Select(m => m.SelectedTargetParameter).Where(p => !string.IsNullOrEmpty(p)).ToList();

            if (selectedTargets.GroupBy(x => x).Any(g => g.Count() > 1))
                errors.Add("выбраны одинаковые целевые параметры");

            if (Mappings.Any(m => !string.IsNullOrEmpty(m.SelectedTargetParameter) && AvailableSourceParameters.Contains(m.SelectedTargetParameter)))
                errors.Add("имя целевого параметра совпадает с системным");

            if (errors.Any())
            {
                ErrorMessage = string.Join(", ", errors);
                return false;
            }

            ErrorMessage = string.Empty;
            return !string.IsNullOrEmpty(Separator) && !string.IsNullOrEmpty(Placeholder) && Mappings.All(m => m.IsFullySelected);
        }
        public void LoadSettings(Settings settings, bool showWarning = false)
        {
            if (settings == null) return;

            var validMappings = new List<MappingData>();
            var missing = new List<string>();

            foreach (var map in settings.Mappings)
            {
                bool srcValid = AvailableSourceParameters.Contains(map.LayerParameter);
                bool tgtValid = AvailableTargetParameters.Contains(map.CustomParameter);

                if (srcValid && tgtValid)
                {
                    validMappings.Add(map);
                }
                else
                {
                    if (!srcValid) missing.Add(map.LayerParameter);
                    if (!tgtValid) missing.Add(map.CustomParameter);
                }
            }

            if (missing.Any() && showWarning)
            {
                MessageBox.Show($"Отсутствуют параметры в проекте:\n{string.Join("\n", missing.Distinct())}", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
            }

            ApplyLoadedSettings(settings);
            this.Mappings.Clear();

            if (validMappings.Any())
            {
                foreach (var map in validMappings)
                    this.Mappings.Add(new ParameterMappingViewModel { SelectedSourceParameter = map.LayerParameter, SelectedTargetParameter = map.CustomParameter });
            }
            else
            {
                this.Mappings.Add(new ParameterMappingViewModel());
            }
        }

        private void ExecuteSave()
        {
            var saveFileDialog = new SaveFileDialog { Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*", Title = "Сохранить настройки параметров" };
            if (saveFileDialog.ShowDialog() == true)
            {
                var settings = GetSettingsToSave();
                File.WriteAllText(saveFileDialog.FileName, JsonConvert.SerializeObject(settings, Formatting.Indented));
            }
        }

        private void ExecuteLoad()
        {
            var openFileDialog = new OpenFileDialog { Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*", Title = "Загрузить настройки параметров" };
            if (openFileDialog.ShowDialog() == true)
            {
                try
                {
                    var settings = DeserializeSettings(File.ReadAllText(openFileDialog.FileName));
                    LoadSettings(settings, showWarning: true);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Ошибка чтения:\n{ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }
    }
}
