using Autodesk.Revit.DB;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Windows;
using System.Xml.Linq;

namespace PaksPlugin
{
    public partial class TagNotchesWindow : Window
    {
        private Document _doc;
        private View _activeView;

        public Family SelectedFamily { get; private set; }
        public Parameter SelectedParameter { get; private set; }
        public Parameter SelectedThicknessParameter { get; private set; }

        private string _settingsPath;

        public TagNotchesWindow(Document doc, View activeView)
        {
            InitializeComponent();
            _doc = doc;
            _activeView = activeView;

            string appData = System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData);
            _settingsPath = System.IO.Path.Combine(appData, "Autodesk", "Revit", "Addins", "2022", "PaksPlugin", "TagNotchesSettings.xml");

            LoadFamilies();
            LoadSettings();
        }

                private void LoadFamilies()
        {
            List<Family> genericAnnotationFamilies = new FilteredElementCollector(_doc)
                .OfClass(typeof(Family))
                .Cast<Family>()
                .Where(f => f.FamilyCategory != null && f.FamilyCategory.Id.IntegerValue == (int)BuiltInCategory.OST_GenericAnnotation)
                .OrderBy(f => f.Name)
                .ToList();

            CmbFamilies.ItemsSource = genericAnnotationFamilies;
        }

        private void CmbFamilies_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            CmbParameters.ItemsSource = null;
            CmbParameters.IsEnabled = false;
            CmbThicknessParams.ItemsSource = null;
            CmbThicknessParams.IsEnabled = false;

            if (CmbFamilies.SelectedItem is Family selectedFamily)
            {
                FamilyInstance instanceOnView = new FilteredElementCollector(_doc, _activeView.Id)
                    .OfClass(typeof(FamilyInstance))
                    .Cast<FamilyInstance>()
                    .FirstOrDefault(x => x.Symbol.Family.Id == selectedFamily.Id);

                if (instanceOnView != null)
                {
                    List<Parameter> textParams = new List<Parameter>();
                    List<Parameter> thickParams = new List<Parameter>();

                    foreach (Parameter p in instanceOnView.Parameters)
                    {
                        if (!p.IsReadOnly)
                        {
                            var type = p.Definition.GetDataType();

                            if (type == SpecTypeId.String.Text)
                            {
                                textParams.Add(p);
                            }

                            if (type == SpecTypeId.Length)
                            {
                                thickParams.Add(p);
                            }
                        }
                    }

                    CmbParameters.ItemsSource = textParams.OrderBy(p => p.Definition.Name).ToList();
                    CmbParameters.IsEnabled = true;

                    CmbThicknessParams.ItemsSource = thickParams.OrderBy(p => p.Definition.Name).ToList();
                    CmbThicknessParams.IsEnabled = true;
                }
                else
                {
                    MessageBox.Show("На активном виде нет ни одного экземпляра выбранного семейства.", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        private void SaveSettings()
        {
            try
            {
                XElement root = new XElement("Settings",
                    new XElement("FamilyName", SelectedFamily?.Name),
                    new XElement("ParameterName", SelectedParameter?.Definition.Name),
                    new XElement("ThicknessParameterName", SelectedThicknessParameter?.Definition.Name)
                );
                root.Save(_settingsPath);
            }
            catch
            {
            }
        }

        private void LoadSettings()
        {
            if (System.IO.File.Exists(_settingsPath))
            {
                try
                {
                    XElement root = XElement.Load(_settingsPath);
                    string savedFamily = root.Element("FamilyName")?.Value;
                    string savedParam = root.Element("ParameterName")?.Value;
                    string savedThickParam = root.Element("ThicknessParameterName")?.Value;

                    if (!string.IsNullOrEmpty(savedFamily))
                    {
                        Family familyToSelect = CmbFamilies.Items.Cast<Family>().FirstOrDefault(f => f.Name == savedFamily);
                        if (familyToSelect != null)
                        {
                            CmbFamilies.SelectedItem = familyToSelect;

                            if (!string.IsNullOrEmpty(savedParam) && CmbParameters.Items != null)
                            {
                                Parameter paramToSelect = CmbParameters.Items.Cast<Parameter>().FirstOrDefault(p => p.Definition.Name == savedParam);
                                if (paramToSelect != null) CmbParameters.SelectedItem = paramToSelect;
                            }

                            if (!string.IsNullOrEmpty(savedThickParam) && CmbThicknessParams.Items != null)
                            {
                                Parameter paramToSelect = CmbThicknessParams.Items.Cast<Parameter>().FirstOrDefault(p => p.Definition.Name == savedThickParam);
                                if (paramToSelect != null) CmbThicknessParams.SelectedItem = paramToSelect;
                            }
                        }
                    }
                }
                catch
                {
                }
            }
        }

        private void BtnOk_Click(object sender, RoutedEventArgs e)
        {
            if (CmbFamilies.SelectedItem == null || CmbParameters.SelectedItem == null || CmbThicknessParams.SelectedItem == null)
            {
                MessageBox.Show("Необходимо выбрать семейство и оба параметра.", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            //if (CmbParameters.SelectedItem == CmbThicknessParams.SelectedItem)
            //{
            //    MessageBox.Show("Параметры совпадают. Пожалуйста, выберите разные параметры.", "Конфликт параметров", MessageBoxButton.OK, MessageBoxImage.Warning);
            //    return;
            //}

            SelectedFamily = CmbFamilies.SelectedItem as Family;
            SelectedParameter = CmbParameters.SelectedItem as Parameter;
            SelectedThicknessParameter = CmbThicknessParams.SelectedItem as Parameter;

            SaveSettings();

            DialogResult = true;
            Close();
        }
    }
}
