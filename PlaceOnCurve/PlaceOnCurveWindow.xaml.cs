using Autodesk.Revit.DB;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace PaksPlugin
{
    public partial class PlaceOnCurveWindow : Window
    {
        public FamilySymbol SelectedSymbol { get; private set; }
        public double StepValueMm { get; private set; }
        public string GroupName { get; private set; } // Новое свойство

        public PlaceOnCurveWindow(List<FamilySymbol> symbols, PlaceOnCurveSettings settings)
        {
            InitializeComponent();
            cmbSymbols.ItemsSource = symbols;

            // 1. Восстанавливаем сохраненный шаг
            txtStep.Text = settings.LastStepValueMm.ToString();

            // 2. Загружаем сохраненное имя группы
            txtGroupName.Text = settings.LastGroupName;

            // 3. Восстанавливаем выбранное семейство (если оно все еще есть в проекте)
            if (symbols.Count > 0)
            {
                var match = symbols.FirstOrDefault(s => s.Name == settings.LastSelectedSymbolName);
                if (match != null)
                {
                    cmbSymbols.SelectedItem = match;
                }
                else
                {
                    cmbSymbols.SelectedIndex = 0; // Если старого семейства нет, берем первое из списка
                }
            }
        }

        private void BtnOk_Click(object sender, RoutedEventArgs e)
        {
            if (cmbSymbols.SelectedItem == null)
            {
                MessageBox.Show("Выберите семейство!");
                return;
            }

            if (!double.TryParse(txtStep.Text, out double step) || step <= 0)
            {
                MessageBox.Show("Введите корректный шаг в миллиметрах!");
                return;
            }

            if (string.IsNullOrWhiteSpace(txtGroupName.Text))
            {
                MessageBox.Show("Введите имя группы!");
                return;
            }

            SelectedSymbol = cmbSymbols.SelectedItem as FamilySymbol;
            StepValueMm = step;
            GroupName = txtGroupName.Text.Trim(); // Сохраняем введенное имя
            DialogResult = true;
            Close();
        }
    }
}

