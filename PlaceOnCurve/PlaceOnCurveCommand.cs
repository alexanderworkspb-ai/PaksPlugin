using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using System;
using System.Collections.Generic;
using System.Linq;

namespace PaksPlugin
{
    [Transaction(TransactionMode.Manual)]
    public class PlaceOnCurveCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIDocument uidoc = commandData.Application.ActiveUIDocument;
            Document doc = uidoc.Document;
            View activeView = uidoc.ActiveView;

            // --- ЗАЩИТА №1: Проверка вида ---
            if (activeView.ViewType == ViewType.ThreeD || activeView.ViewType == ViewType.Schedule)
            {
                TaskDialog.Show("Ошибка", "Эта команда работает только на 2D-видах (Планы, Разрезы, Чертежные виды). Пожалуйста, перейдите на подходящий вид.");
                return Result.Failed;
            }

            // Собираем типовые аннотации
            List<FamilySymbol> symbols = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_GenericAnnotation)
                .WhereElementIsElementType()
                .Cast<FamilySymbol>()
                .OrderBy(s => s.Name)
                .ToList();

            if (symbols.Count == 0)
            {
                TaskDialog.Show("Ошибка", "В проекте нет загруженных типовых аннотаций.");
                return Result.Failed;
            }

            // --- ЧТЕНИЕ НАСТРОЕК ---
            PlaceOnCurveSettings settings = PlaceOnCurveSettings.Load();

            // Передаем настройки в окно
            PlaceOnCurveWindow window = new PlaceOnCurveWindow(symbols, settings);
            if (window.ShowDialog() != true)
                return Result.Cancelled;

            FamilySymbol symbolToPlace = window.SelectedSymbol;
            double stepFeet = window.StepValueMm / 304.8;
            string groupNameInput = window.GroupName; // Получаем имя группы

            // --- ЗАПИСЬ НАСТРОЕК ---
            settings.LastSelectedSymbolName = symbolToPlace.Name;
            settings.LastStepValueMm = window.StepValueMm;
            settings.LastGroupName = groupNameInput; // Сохраняем имя группы
            settings.Save();

            try
            {
                // Выбор стен
                IList<Reference> wallRefs = uidoc.Selection.PickObjects(ObjectType.Element, new WallSelectionFilter(), "Выберите цепь стен и нажмите Готово (Esc для отмены)");

                List<Curve> curves = new List<Curve>();
                foreach (Reference r in wallRefs)
                {
                    Wall wall = doc.GetElement(r) as Wall;
                    LocationCurve locCurve = wall.Location as LocationCurve;
                    if (locCurve != null)
                        curves.Add(locCurve.Curve);
                }

                List<Curve> sortedCurves = SortCurvesEndToEnd(curves);

                // --- ЗАЩИТА №2: Опциональные точки ---
                XYZ startPoint = null;
                XYZ endPoint = null;

                try
                {
                    startPoint = uidoc.Selection.PickPoint(ObjectSnapTypes.Nearest, "Укажите точку НАЧАЛА (или нажмите Esc, чтобы начать от края)");
                }
                catch (Autodesk.Revit.Exceptions.OperationCanceledException) { }

                try
                {
                    endPoint = uidoc.Selection.PickPoint(ObjectSnapTypes.Nearest, "Укажите точку КОНЦА (или нажмите Esc, чтобы достроить до края)");
                }
                catch (Autodesk.Revit.Exceptions.OperationCanceledException) { }

                // Транзакция
                using (Transaction t = new Transaction(doc, "Расстановка аннотаций по цепи"))
                {
                    t.Start();
                    if (!symbolToPlace.IsActive) symbolToPlace.Activate();

                    // Передаем в метод имя группы
                    PlaceAlongSortedCurves(doc, activeView, symbolToPlace, sortedCurves, stepFeet, startPoint, endPoint, groupNameInput);

                    t.Commit();
                }

                return Result.Succeeded;
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                return Result.Cancelled;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return Result.Failed;
            }
        }

        // Метод расстановки с учетом того, что точки могут быть null
        private void PlaceAlongSortedCurves(Document doc, View view, FamilySymbol symbol, List<Curve> curves, double step, XYZ startPt, XYZ endPt, string baseGroupName)
        {
            List<ElementId> createdIds = new List<ElementId>();

            bool hasStarted = (startPt == null);
            double remainder = 0;

            foreach (Curve curve in curves)
            {
                double length = curve.Length;
                double currentDist = 0;

                if (!hasStarted)
                {
                    IntersectionResult startProj = curve.Project(startPt);
                    if (startProj != null && startProj.Distance < 2.0)
                    {
                        hasStarted = true;
                        currentDist = curve.ComputeNormalizedParameter(startProj.Parameter) * length;
                    }
                    else continue;
                }
                else
                {
                    currentDist = remainder;
                }

                double limitDist = length;
                bool isEndHere = false;

                if (endPt != null)
                {
                    IntersectionResult endProj = curve.Project(endPt);
                    if (endProj != null && endProj.Distance < 2.0)
                    {
                        isEndHere = true;
                        limitDist = curve.ComputeNormalizedParameter(endProj.Parameter) * length;
                    }
                }

                if (isEndHere && currentDist > limitDist)
                {
                    double temp = currentDist;
                    currentDist = limitDist;
                    limitDist = temp;
                }

                while (currentDist <= limitDist)
                {
                    double normParam = currentDist / length;
                    Transform derivatives = curve.ComputeDerivatives(normParam, true);
                    XYZ point = derivatives.Origin;
                    XYZ tangent = derivatives.BasisX.Normalize();

                    FamilyInstance inst = doc.Create.NewFamilyInstance(point, symbol, view);

                    double angle = XYZ.BasisX.AngleOnPlaneTo(tangent, XYZ.BasisZ);
                    if (Math.Abs(angle) > 0.001)
                    {
                        Line axis = Line.CreateBound(point, point + XYZ.BasisZ);
                        ElementTransformUtils.RotateElement(doc, inst.Id, axis, angle);
                    }

                    createdIds.Add(inst.Id);
                    currentDist += step;
                }

                remainder = currentDist - limitDist;

                if (isEndHere) break;
            }

            // Группируем элементы и задаем уникальное имя по паттерну
            if (createdIds.Count > 1)
            {
                Group group = doc.Create.NewGroup(createdIds);

                // Собираем имена уже существующих групп в проекте (чтобы избежать ошибки дублирования имени)
                var existingGroupNames = new FilteredElementCollector(doc)
                    .OfClass(typeof(GroupType))
                    .Select(g => g.Name)
                    .ToHashSet();

                int number = 1;
                string uniqueName;

                // Подбираем первое свободное имя в формате: АР_Группа_ИМЯ_01
                do
                {
                    uniqueName = $"АР_Группа_{baseGroupName}_{number:D2}";
                    number++;
                } while (existingGroupNames.Contains(uniqueName));

                group.GroupType.Name = uniqueName;
            }
        }

        private List<Curve> SortCurvesEndToEnd(List<Curve> curves)
        {
            if (curves.Count <= 1) return curves;

            List<Curve> sorted = new List<Curve> { curves[0] };
            List<Curve> remaining = new List<Curve>(curves);
            remaining.RemoveAt(0);

            double tolerance = 0.01;

            while (remaining.Count > 0)
            {
                Curve lastCurve = sorted.Last();
                XYZ endPt = lastCurve.GetEndPoint(1);
                bool found = false;

                for (int i = 0; i < remaining.Count; i++)
                {
                    Curve candidate = remaining[i];
                    if (candidate.GetEndPoint(0).DistanceTo(endPt) < tolerance)
                    {
                        sorted.Add(candidate);
                        remaining.RemoveAt(i);
                        found = true;
                        break;
                    }
                    else if (candidate.GetEndPoint(1).DistanceTo(endPt) < tolerance)
                    {
                        sorted.Add(candidate.CreateReversed());
                        remaining.RemoveAt(i);
                        found = true;
                        break;
                    }
                }

                if (!found)
                {
                    sorted.Add(remaining[0]);
                    remaining.RemoveAt(0);
                }
            }
            return sorted;
        }
    }
}
