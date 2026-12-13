using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;
using System.Linq;

namespace PaksPlugin
{
    [Transaction(TransactionMode.Manual)]
    [Regeneration(RegenerationOption.Manual)]
    public class PlaceNotchesCommand : IExternalCommand
    {
        // Константы для настроек (в будущем можно вынести в UI)
        // double minWallLength = 1000 / 304;
        // double joinTolerance = 1000 / 304;

        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIApplication uiapp = commandData.Application;
            UIDocument uidoc = uiapp.ActiveUIDocument;
            Document doc = uidoc.Document;
            View activeView = doc.ActiveView;

            // Проверка типа активного вида
            if (activeView.ViewType != ViewType.FloorPlan && activeView.ViewType != ViewType.Section)
            {
                TaskDialog.Show("Ошибка", "Команда работает только на планах этажей или разрезах.");
                return Result.Cancelled;
            }

            // Собираем аннотативные семейства
            List<FamilySymbol> allNotches = GetNotchSymbols(doc);

            if (allNotches.Count == 0)
            {
                TaskDialog.Show("Ошибка", "В проекте не найдены аннотативные семейства (Типовые аннотации).");
                return Result.Failed;
            }

            // Подготавливаем список имен для интерфейса (Формат: "ИмяСемейства : ИмяТипа")
            List<string> notchNames = allNotches
                .Select(x => $"{x.Family.Name} : {x.Name}")
                .ToList();

            // 1. ВЫЗОВ ПОЛЬЗОВАТЕЛЬСКОГО ИНТЕРФЕЙСА
            bool isSection = activeView.ViewType == ViewType.Section;
            PlaceNotchesWindow window = new PlaceNotchesWindow(notchNames, isSection);
            bool? dialogResult = window.ShowDialog();

            // Если пользователь закрыл окно крестиком или нажал отмену
            if (dialogResult != true)
            {
                return Result.Cancelled;
            }

            // 2. ПОЛУЧЕНИЕ НАСТРОЕК
            double minSegmentLengthUI = window.MinSegmentLength / 304.8;
            double mergeToleranceUI = window.MergeDistance / 304.8;

            string selectedWallNotchFullName = window.SelectedWallNotchFamilyName;
            string selectedColumnNotchFullName = window.SelectedColumnNotchFamilyName;
            bool placeOnWalls = window.PlaceOnWalls;
            bool placeOnColumns = window.PlaceOnColumns;

            if (!placeOnWalls && !placeOnColumns)
            {
                TaskDialog.Show("Отмена", "Не выбраны элементы для размещения засечек.");
                return Result.Cancelled;
            }

            // 3. ПОИСК ВЫБРАННЫХ ТИПОРАЗМЕРОВ
            FamilySymbol wallNotchSymbol = null;
            if (placeOnWalls && !string.IsNullOrEmpty(selectedWallNotchFullName))
            {
                string[] nameParts = selectedWallNotchFullName.Split(new string[] { " : " }, StringSplitOptions.None);
                if (nameParts.Length == 2)
                {
                    wallNotchSymbol = allNotches.FirstOrDefault(x => x.Family.Name == nameParts[0] && x.Name == nameParts[1]);
                }

                if (wallNotchSymbol == null)
                {
                    message = $"Выбранный тип для стен '{selectedWallNotchFullName}' не найден в проекте.";
                    return Result.Failed;
                }
            }

            FamilySymbol columnNotchSymbol = null;
            if (placeOnColumns && !string.IsNullOrEmpty(selectedColumnNotchFullName))
            {
                string[] colNameParts = selectedColumnNotchFullName.Split(new string[] { " : " }, StringSplitOptions.None);
                if (colNameParts.Length == 2)
                {
                    columnNotchSymbol = allNotches.FirstOrDefault(x => x.Family.Name == colNameParts[0] && x.Name == colNameParts[1]);
                }

                if (columnNotchSymbol == null)
                {
                    message = $"Выбранный тип для колонн '{selectedColumnNotchFullName}' не найден в проекте.";
                    return Result.Failed;
                }
            }

            // 4. ОСНОВНАЯ ТРАНЗАКЦИЯ
            using (TransactionGroup tg = new TransactionGroup(doc, "Расстановка засечек"))
            {
                tg.Start();

                try
                {
                    NotchStats totalStats = new NotchStats();

                    if (activeView.ViewType == ViewType.FloorPlan)
                    {
                        if (placeOnWalls && wallNotchSymbol != null)
                        {
                            totalStats.Add(NotchPlacementLogic.PlaceOnWallsInPlan(doc, activeView, wallNotchSymbol, minSegmentLengthUI, mergeToleranceUI));
                        }

                        if (placeOnColumns && columnNotchSymbol != null)
                        {
                            totalStats.Add(NotchPlacementLogic.PlaceOnColumnsInPlan(doc, activeView, columnNotchSymbol, mergeToleranceUI));
                        }
                    }
                    else
                    {
                        if (placeOnWalls && wallNotchSymbol != null)
                        {
                            totalStats.Add(NotchPlacementLogic.PlaceOnVerticalStructures(doc, activeView, wallNotchSymbol, minSegmentLengthUI, mergeToleranceUI));
                        }

                        if (placeOnColumns && columnNotchSymbol != null)
                        {
                            totalStats.Add(NotchPlacementLogic.PlaceOnHorizontalStructures(doc, activeView, columnNotchSymbol, minSegmentLengthUI, mergeToleranceUI));
                        }
                    }
                    tg.Assimilate();

                    string resultMsg = $"Размещение завершено.\n\n" +
                                       $"Размещено: {totalStats.Placed}\n" +
                                       $"Пропущено: {totalStats.Skipped}\n" +
                                       $"Ошибок: {totalStats.Errors}";

                    TaskDialog.Show("Готово", resultMsg);
                    return Result.Succeeded;
                }
                catch (Exception ex)
                {
                    message = ex.Message;
                    tg.RollBack();
                    return Result.Failed;
                }
            }
        }

        private List<FamilySymbol> GetNotchSymbols(Document doc)
        {
            // Собираем все типоразмеры аннотаций в проекте
            return new FilteredElementCollector(doc)
                .OfClass(typeof(FamilySymbol))
                .OfCategory(BuiltInCategory.OST_GenericAnnotation)
                .Cast<FamilySymbol>()
                .OrderBy(x => x.Family.Name) // Сортируем по имени семейства
                .ThenBy(x => x.Name)        // Потом по имени типа
                .ToList();
        }
    }
}

