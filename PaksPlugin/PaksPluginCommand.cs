using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows.Media.Imaging;

namespace PaksPlugin
{
    public class PaksPluginCommand : IExternalApplication
    {
        public Result OnStartup(UIControlledApplication application)
        {
            // Общая вкладка для всего плагина
            string tabName = "PaksPlugin";
            application.CreateRibbonTab(tabName);
            string currentAssemblyDir = System.IO.Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);

            // 1. Панель вызова команд для записи значений в строку
            RibbonPanel combValuesPanel = application.CreateRibbonPanel(tabName, "Объединение значений");

            // 1.1 Кнопка вызова команды для записи свойств слоев в параметр типоразмера конструкции
            string layersToStringAssemblyPath = System.IO.Path.Combine(currentAssemblyDir, "LayersToString.dll");
            Assembly.LoadFrom(layersToStringAssemblyPath);

            PushButtonData btnLayersToStringSettings = new PushButtonData(
                "LayersToStringSettings",
                "Слои в строку",
                layersToStringAssemblyPath,
                "PaksPlugin.LayersToStringCommand");

            string layersToStringIconPath = "pack://application:,,,/LayersToString;component/LayersToString.ico";
            btnLayersToStringSettings.LargeImage = new BitmapImage(new Uri(layersToStringIconPath));

            btnLayersToStringSettings.ToolTip = "Команда объединяет значения выбранного параметра(ов) слоёв конструкции " +
                "и записывает их в выбранный параметр(ы) типоразмера конструкции.";

            combValuesPanel.AddItem(btnLayersToStringSettings);

            // 1.2 Кнопка вызова команды для записи свойств видов в параметр листа
            string viewsToStringAssemblyPath = System.IO.Path.Combine(currentAssemblyDir, "ViewsToString.dll");
            Assembly.LoadFrom(viewsToStringAssemblyPath);

            PushButtonData btnViewsToStringSettings = new PushButtonData(
                "ViewsToStringSettings",
                "Виды в строку",
                viewsToStringAssemblyPath,
                "PaksPlugin.ViewsToStringCommand");

            string viewsToStringIconPath = "pack://application:,,,/ViewsToString;component/ViewsToString.ico";
            btnViewsToStringSettings.LargeImage = new BitmapImage(new Uri(viewsToStringIconPath));

            btnViewsToStringSettings.ToolTip = "Команда объединяет значения выбранного параметра(ов) видов на листе " +
                "и записывает их в выбранный параметр(ы) листа.";

            combValuesPanel.AddItem(btnViewsToStringSettings);

            // 2. Кнопка вызова настроек построения отделки
            RibbonPanel finishingPanel = application.CreateRibbonPanel(tabName, "Отделка");

            string finishingAssemblyPath = System.IO.Path.Combine(currentAssemblyDir, "Finishing.dll");
            Assembly.LoadFrom(finishingAssemblyPath);

            PushButtonData btnFinishingSettings = new PushButtonData(
                "FinishingSettings",
                "Построить\nотделку",
                finishingAssemblyPath,
                "PaksPlugin.FinishingCommand");

            string finishingIconPath = "pack://application:,,,/Finishing;component/Finishing.ico";
            btnFinishingSettings.LargeImage = new BitmapImage(new Uri(finishingIconPath));

            btnFinishingSettings.ToolTip = "Команда выполняет построение отделки по параметрам помещения, в которых определены его типоразмеры.";

            finishingPanel.AddItem(btnFinishingSettings);

            // 3. Кнопки вызова команд для размещения засечек и формирования марок
            RibbonPanel notchPanel = application.CreateRibbonPanel(tabName, "Маркировка конструкций");

            // 3.1 Кнопка вызова команды для размещения засечек
            string placeNotchesAssemblyPath = System.IO.Path.Combine(currentAssemblyDir, "PlaceNotches.dll");
            Assembly.LoadFrom(placeNotchesAssemblyPath);

            PushButtonData btnPlaceNotchesSettings = new PushButtonData(
                "PlaceNotches",
                "Разместить\nзасечки",
                placeNotchesAssemblyPath,
                "PaksPlugin.PlaceNotchesCommand");

            string placeNotchesIconPath = "pack://application:,,,/PlaceNotches;component/PlaceNotches.ico";
            btnPlaceNotchesSettings.LargeImage = new BitmapImage(new Uri(placeNotchesIconPath));

            btnPlaceNotchesSettings.ToolTip = "Команда выполняет размещение марок (засечек) на стенах, перекрытиях и колоннах. " +
                "Работает на планах и на разрезах.";

            notchPanel.AddItem(btnPlaceNotchesSettings);

            // 3.2 Кнопка вызова команды для формирования значений параметра марки у засечек

            string tagNotchesAssemblyPath = System.IO.Path.Combine(currentAssemblyDir, "TagNotches.dll");
            Assembly.LoadFrom(tagNotchesAssemblyPath);

            PushButtonData btnTagNotchesSettings = new PushButtonData(
                "TagNotches",
                "Маркировать\nзасечки",
                tagNotchesAssemblyPath,
                "PaksPlugin.TagNotchesCommand");

            string tagNotchesIconPath = "pack://application:,,,/TagNotches;component/TagNotches.ico";
            btnTagNotchesSettings.LargeImage = new BitmapImage(new Uri(tagNotchesIconPath));

            btnTagNotchesSettings.ToolTip = "Команда формирует значения марок (засечек), размещенных на виде. " +
                "Работает на планах и на разрезах.";

            notchPanel.AddItem(btnTagNotchesSettings);

            // 4 Кнопка вызова команды для расстановки УГО вдоль кривой
            RibbonPanel placeOnCurvePanel = application.CreateRibbonPanel(tabName, "Прочее");

            string placeOnCurveAssemblyPath = System.IO.Path.Combine(currentAssemblyDir, "PlaceOnCurve.dll");
            Assembly.LoadFrom(placeOnCurveAssemblyPath);

            PushButtonData btnPlaceOnCurveSettings = new PushButtonData(
                "PlaceOnCurve",
                "УГО по траектории",
                placeOnCurveAssemblyPath,
                "PaksPlugin.PlaceOnCurveCommand");

            string placeOnCurveIconPath = "pack://application:,,,/PlaceOnCurve;component/PlaceOnCurve.ico";
            btnPlaceOnCurveSettings.LargeImage = new BitmapImage(new Uri(placeOnCurveIconPath));

            btnPlaceOnCurveSettings.ToolTip = "Команда выполняет размещение выбранного УГО вдоль оси стены с заданным шагом.";

            placeOnCurvePanel.AddItem(btnPlaceOnCurveSettings);

            /*
                        try
            {
                RegisterUpdaters(application);
            }
            catch (Exception ex)
            {
                TaskDialog.Show("ошибка регистрации апдейтера", ex.Message);
            }
            */
            return Result.Succeeded;
        }
        public Result OnShutdown(UIControlledApplication application)
        {
            return Result.Succeeded;
        }
        /*
        private void RegisterUpdaters(UIControlledApplication application)
        {
            // Создаем экземпляр нашего апдейтера и передаем AddInId текущего плагина
            MultiValueParameterUpdater updater = new MultiValueParameterUpdater(application.ActiveAddInId);

            // Регистрируем его в реестре апдейтеров Revit
            if (!UpdaterRegistry.IsUpdaterRegistered(updater.GetUpdaterId()))
            {
                UpdaterRegistry.RegisterUpdater(updater);
            }
            // Создаем универсальный фильтр для всех многослойных элементов (HostObject)
            ElementMulticlassFilter hostCfgFilter = new ElementMulticlassFilter(new List<Type>
            {
                typeof(Wall),
                typeof(Floor),
                typeof(RoofBase),
                typeof(Ceiling)
            });

            // Добавляем триггер на изменение состава конструкции (типа)
            UpdaterRegistry.AddTrigger(
                updater.GetUpdaterId(),
                hostCfgFilter,
                Element.GetChangeTypeParameter(new ElementId(BuiltInParameter.SYMBOL_ID_PARAM))
            );

            // Добавляем триггер на изменение геометрии
            UpdaterRegistry.AddTrigger(
                updater.GetUpdaterId(),
                hostCfgFilter,
                Element.GetChangeTypeGeometry()
            );

            // Примечание: Для защиты от ручной перезаписи конкретного текстового параметра 
            // нам нужно будет добавить третий триггер (ChangeTypeParameter) 
            // после того, как мы вытащим ID этого параметра из твоих настроек в ProjectInfo.
        }*/
    }
}
