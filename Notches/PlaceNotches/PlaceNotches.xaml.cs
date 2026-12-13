using System.Collections.Generic;
using System.Windows;
using System.Globalization;

namespace PaksPlugin
{
    public partial class PlaceNotchesWindow : Window
    {
        public string SelectedWallNotchFamilyName { get; private set; }
        public string SelectedColumnNotchFamilyName { get; private set; }
        public bool PlaceOnWalls { get; private set; }
        public bool PlaceOnColumns { get; private set; }
        public double MinSegmentLength { get; private set; }
        public double MergeDistance { get; private set; }

        private PlaceNotchesSettings _settings;
        bool _isSection;

        public PlaceNotchesWindow(List<string> familyNames, bool isSection)
        {
            InitializeComponent();

            _isSection = isSection; // Сохраняем состояние
            CmbWallNotchFamily.ItemsSource = familyNames;
            CmbColumnNotchFamily.ItemsSource = familyNames;

            // Загрузка настроек
            _settings = PlaceNotchesSettings.Load();

            if (isSection)
            {
                TxtMinSegmentLength.Text = _settings.MinSegmentLengthSection.ToString("F2", CultureInfo.InvariantCulture);
                TxtMergeDistance.Text = _settings.MergeDistanceSection.ToString("F2", CultureInfo.InvariantCulture);
                ChkPlaceOnWalls.IsChecked = _settings.PlaceOnVerticalStructures;
                ChkPlaceOnColumns.IsChecked = _settings.PlaceOnHorizontalStructures;

                ChkPlaceOnWalls.Content = "Вертикальные конструкции:";
                ChkPlaceOnColumns.Content = "Горизонтальные конструкции:";
            }
            else
            {
                TxtMinSegmentLength.Text = _settings.MinSegmentLengthPlan.ToString("F2", CultureInfo.InvariantCulture);
                TxtMergeDistance.Text = _settings.MergeDistancePlan.ToString("F2", CultureInfo.InvariantCulture);
                ChkPlaceOnWalls.IsChecked = _settings.PlaceOnWalls;
                ChkPlaceOnColumns.IsChecked = _settings.PlaceOnColumns;
            }

            // Маршрутизация загрузки семейств
            string lastWallFamily = _isSection ? _settings.VerticalStructureNotchFamily : _settings.WallNotchFamily;
            string lastColumnFamily = _isSection ? _settings.HorizontalStructureNotchFamilySection : _settings.ColumnNotchFamily;

            if (familyNames.Contains(lastWallFamily))
            {
                CmbWallNotchFamily.SelectedItem = lastWallFamily;
            }
            else if (familyNames.Count > 0)
            {
                CmbWallNotchFamily.SelectedIndex = 0;
            }

            if (familyNames.Contains(lastColumnFamily))
            {
                CmbColumnNotchFamily.SelectedItem = lastColumnFamily;
            }
            else if (familyNames.Count > 0)
            {
                CmbColumnNotchFamily.SelectedIndex = 0;
            }
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            SelectedWallNotchFamilyName = CmbWallNotchFamily.SelectedItem?.ToString();
            SelectedColumnNotchFamilyName = CmbColumnNotchFamily.SelectedItem?.ToString();
            PlaceOnWalls = ChkPlaceOnWalls.IsChecked ?? false;
            PlaceOnColumns = ChkPlaceOnColumns.IsChecked ?? false;

            // Надежный парсинг чисел через InvariantCulture
            string minLenText = TxtMinSegmentLength.Text.Replace(",", ".");
            if (double.TryParse(minLenText, NumberStyles.Any, CultureInfo.InvariantCulture, out double minLength))
                MinSegmentLength = minLength;
            else
                MinSegmentLength = 1000.0;

            string mergeDistText = TxtMergeDistance.Text.Replace(",", ".");
            if (double.TryParse(mergeDistText, NumberStyles.Any, CultureInfo.InvariantCulture, out double mergeDist))
                MergeDistance = mergeDist;
            else
                MergeDistance = 700.0;

            // Маршрутизация сохранения семейств и настроек
            if (_isSection)
            {
                _settings.VerticalStructureNotchFamily = SelectedWallNotchFamilyName;
                _settings.HorizontalStructureNotchFamilySection = SelectedColumnNotchFamilyName;

                _settings.PlaceOnVerticalStructures = PlaceOnWalls;
                _settings.PlaceOnHorizontalStructures = PlaceOnColumns;
                _settings.MinSegmentLengthSection = MinSegmentLength;
                _settings.MergeDistanceSection = MergeDistance;
            }
            else
            {
                _settings.WallNotchFamily = SelectedWallNotchFamilyName;
                _settings.ColumnNotchFamily = SelectedColumnNotchFamilyName;

                _settings.PlaceOnWalls = PlaceOnWalls;
                _settings.PlaceOnColumns = PlaceOnColumns;
                _settings.MinSegmentLengthPlan = MinSegmentLength;
                _settings.MergeDistancePlan = MergeDistance;
            }

            _settings.Save();

            this.DialogResult = true;
            this.Close();
        }
    }
}

