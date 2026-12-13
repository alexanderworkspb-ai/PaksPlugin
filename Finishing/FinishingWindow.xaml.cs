using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;

namespace PaksPlugin
{
    public partial class FinishingWindow : Window
    {
        public FinishingSettings CurrentSettings { get; private set; }
        public bool IsCancelled { get; private set; } = true;

        public FinishingWindow(Document doc, List<Room> selectedRooms)
        {
            InitializeComponent();
            TxtRoomCount.Text = $"Количество выбранных помещений: {selectedRooms.Count}";

            PopulateParameters(selectedRooms.First());
            LoadSettingsToUI();
        }

        private void PopulateParameters(Room sampleRoom)
        {
            List<string> textParameters = new List<string>();

            foreach (Parameter param in sampleRoom.Parameters)
            {
                if (param.StorageType == StorageType.String && param.IsReadOnly == false)
                {
                    textParameters.Add(param.Definition.Name);
                }
            }

            textParameters.Sort();

            CmbFloorParams.ItemsSource = textParameters;
            CmbWallParams.ItemsSource = textParameters;
            CmbCeilingParams.ItemsSource = textParameters;
            CmbTargetParam.ItemsSource = textParameters;
        }

        private void LoadSettingsToUI()
        {
            FinishingSettings settings = SettingsManager.Load();

            ChkFloor.IsChecked = settings.GenerateFloor;
            ChkWall.IsChecked = settings.GenerateWall;
            ChkCeiling.IsChecked = settings.GenerateCeiling;

            if (CmbFloorParams.Items.Contains(settings.FloorParam))
                CmbFloorParams.SelectedItem = settings.FloorParam;
            if (CmbWallParams.Items.Contains(settings.WallParam))
                CmbWallParams.SelectedItem = settings.WallParam;
            if (CmbCeilingParams.Items.Contains(settings.CeilingParam))
                CmbCeilingParams.SelectedItem = settings.CeilingParam;
            if (CmbTargetParam.Items.Contains(settings.TargetParam))
                CmbTargetParam.SelectedItem = settings.TargetParam;

            ChkFloorBounding.IsChecked = settings.FloorBounding;
            ChkWallBounding.IsChecked = settings.WallBounding;
            ChkCeilingBounding.IsChecked = settings.CeilingBounding;
            ChkJoinWalls.IsChecked = settings.JoinWalls;
        }

        private void BtnOk_Click(object sender, RoutedEventArgs e)
        {
            if ((ChkFloor.IsChecked == true && CmbFloorParams.SelectedItem == null) ||
                (ChkWall.IsChecked == true && CmbWallParams.SelectedItem == null) ||
                (ChkCeiling.IsChecked == true && CmbCeilingParams.SelectedItem == null) ||
                CmbTargetParam.SelectedItem == null)
            {
                MessageBox.Show("Пожалуйста, выберите параметры для всех отмеченных типов отделки, а также целевой параметр.", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            CurrentSettings = new FinishingSettings
            {
                GenerateFloor = ChkFloor.IsChecked ?? false,
                GenerateWall = ChkWall.IsChecked ?? false,
                GenerateCeiling = ChkCeiling.IsChecked ?? false,

                FloorParam = (ChkFloor.IsChecked ?? false) ? CmbFloorParams.SelectedItem.ToString() : null,
                WallParam = (ChkWall.IsChecked ?? false) ? CmbWallParams.SelectedItem.ToString() : null,
                CeilingParam = (ChkCeiling.IsChecked ?? false) ? CmbCeilingParams.SelectedItem.ToString() : null,
                TargetParam = CmbTargetParam.SelectedItem.ToString(),

                FloorBounding = ChkFloorBounding.IsChecked ?? false,
                WallBounding = ChkWallBounding.IsChecked ?? false,
                CeilingBounding = ChkCeilingBounding.IsChecked ?? false,
                JoinWalls = ChkJoinWalls.IsChecked ?? false
            };

            SettingsManager.Save(CurrentSettings);

            IsCancelled = false;
            this.Close();
        }

        private void BtnClear_Click(object sender, RoutedEventArgs e)
        {
            CmbFloorParams.SelectedItem = null;
            CmbWallParams.SelectedItem = null;
            CmbCeilingParams.SelectedItem = null;
            CmbTargetParam.SelectedItem = null;

            ChkFloor.IsChecked = true;
            ChkWall.IsChecked = true;
            ChkCeiling.IsChecked = true;

            ChkFloorBounding.IsChecked = false;
            ChkWallBounding.IsChecked = false;
            ChkCeilingBounding.IsChecked = false;
            ChkJoinWalls.IsChecked = false;

            SettingsManager.Save(new FinishingSettings());
        }
    }
}
