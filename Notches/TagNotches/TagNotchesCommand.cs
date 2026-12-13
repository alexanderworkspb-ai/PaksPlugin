using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using System;
using System.Collections.Generic;
using System.Linq;

namespace PaksPlugin
{
    [Transaction(TransactionMode.Manual)]
    public class TagNotchesCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIApplication uiapp = commandData.Application;
            Document doc = uiapp.ActiveUIDocument.Document;
            View activeView = doc.ActiveView;

            if (activeView.ViewType != ViewType.FloorPlan && activeView.ViewType != ViewType.Section)
            {
                TaskDialog.Show("Ошибка", "Активный вид должен быть планом этажа или разрезом.");
                return Result.Failed;
            }

            TagNotchesWindow window = new TagNotchesWindow(doc, activeView);
            if (window.ShowDialog() != true) return Result.Cancelled;

            ElementId selectedFamilyId = window.SelectedFamily.Id;
            string selectedParamName = window.SelectedParameter.Definition.Name;
            string selectedThickParamName = window.SelectedThicknessParameter.Definition.Name;

            TaskDialog selectionDialog = new TaskDialog("Выбор засечек");
            selectionDialog.MainInstruction = "Выберите область обработки:";
            selectionDialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Выбрать все на виде");
            selectionDialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "Выбрать вручную");

            TaskDialogResult selectionResult = selectionDialog.Show();
            if (selectionResult != TaskDialogResult.CommandLink1 && selectionResult != TaskDialogResult.CommandLink2)
            {
                return Result.Cancelled;
            }

            List<FamilyInstance> notchesToProcess = new List<FamilyInstance>();

            if (selectionResult == TaskDialogResult.CommandLink2)
            {
                try
                {
                    IList<Reference> refs = uiapp.ActiveUIDocument.Selection.PickObjects(ObjectType.Element, new NotchSelectionFilter(selectedFamilyId), "Выберите засечки");
                    notchesToProcess = refs.Select(r => doc.GetElement(r)).Cast<FamilyInstance>().ToList();
                }
                catch (Autodesk.Revit.Exceptions.OperationCanceledException)
                {
                    return Result.Cancelled;
                }
            }
            else
            {
                notchesToProcess = new FilteredElementCollector(doc, activeView.Id)
                    .OfClass(typeof(FamilyInstance))
                    .Cast<FamilyInstance>()
                    .Where(x => x.Symbol.Family.Id == selectedFamilyId)
                    .ToList();
            }

            if (!notchesToProcess.Any())
            {
                TaskDialog.Show("Внимание", "Среди выбранных элементов нет ни одной засечки указанного семейства.");
                return Result.Failed;
            }

            bool overwrite = true;

            if (selectionResult == TaskDialogResult.CommandLink1)
            {
                bool hasFilledMarks = notchesToProcess.Any(n =>
                {
                    Parameter p = n.LookupParameter(selectedParamName);
                    return p != null && p.HasValue && !string.IsNullOrWhiteSpace(p.AsString());
                });

                if (hasFilledMarks)
                {
                    TaskDialogResult result = TaskDialog.Show("Внимание", "Перезаписать существующие значения марок?",
                        TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No | TaskDialogCommonButtons.Cancel);

                    if (result == TaskDialogResult.Cancel) return Result.Cancelled;
                    if (result == TaskDialogResult.No) overwrite = false;
                }
            }

            int updatedCount = 0;
            int skippedCount = 0;
            int errorCount = 0;

            using (Transaction t = new Transaction(doc, "Обновление марок и толщины засечек"))
            {
                t.Start();
                foreach (FamilyInstance notch in notchesToProcess)
                {
                    try
                    {
                        Parameter tagParam = notch.LookupParameter(selectedParamName);

                        if (!overwrite && tagParam != null && tagParam.HasValue && !string.IsNullOrWhiteSpace(tagParam.AsString()))
                        {
                            skippedCount++;
                            continue;
                        }

                        string tagString = TagNotch(notch, doc);

                        if (tagParam != null && !string.IsNullOrEmpty(tagString))
                        {
                            tagParam.Set(tagString);
                        }

                        Parameter thickParam = notch.LookupParameter(selectedThickParamName);
                        if (thickParam != null && !thickParam.IsReadOnly)
                        {
                            Element hostElement = GeometryUtils.GetHostElement(notch, activeView);
                            double thicknessMm = 0;

                            if (hostElement is Wall wall)
                            {
                                thicknessMm = wall.Width * 304.8;
                            }
                            else if (hostElement is Floor floor)
                            {
                                Parameter hostThickParam = floor.get_Parameter(BuiltInParameter.FLOOR_ATTR_THICKNESS_PARAM);
                                if (hostThickParam != null) thicknessMm = hostThickParam.AsDouble() * 304.8;
                            }

                            if (thicknessMm > 0 && activeView.Scale > 0)
                            {
                                double scaledThickness = thicknessMm / activeView.Scale;

                                if (thickParam.StorageType == StorageType.String)
                                    thickParam.Set(Math.Round(scaledThickness, 1).ToString());
                                else if (thickParam.StorageType == StorageType.Integer)
                                    thickParam.Set((int)Math.Round(scaledThickness));
                                else if (thickParam.StorageType == StorageType.Double)
                                {
                                    if (thickParam.Definition.GetDataType() == SpecTypeId.Length)
                                        thickParam.Set(scaledThickness / 304.8);
                                    else
                                        thickParam.Set(scaledThickness);
                                }
                            }
                        }

                        updatedCount++;
                    }
                    catch
                    {
                        errorCount++;
                    }
                }
                t.Commit();
            }

            TaskDialog.Show("Отчет", $"Завершено!\n\nЗаписано: {updatedCount}\nПропущено: {skippedCount}\nОшибок: {errorCount}");
            return Result.Succeeded;
        }

        private string TagNotch(FamilyInstance notch, Document doc)
        {
            string tagIndex = string.Empty;
            string tagA = string.Empty;
            string tagB = "0";
            string tagC = "0";

            View activeView = doc.ActiveView;
            Element hostElement = GeometryUtils.GetHostElement(notch, activeView);

            if (hostElement == null) return string.Empty;

            bool isPlan = activeView.ViewType == ViewType.FloorPlan;
            bool isSection = activeView.ViewType == ViewType.Section;

            // Марка несущего элемента (общее для всех)
            string hostMark = GeometryUtils.GetTypeParameterValue(hostElement, BuiltInParameter.ALL_MODEL_TYPE_MARK);
            if (!string.IsNullOrEmpty(hostMark)) tagA = hostMark;

            // --- ОБРАБОТКА СТЕН (Общая логика для Плана и Разреза) ---
            if (hostElement.Category.Id.IntegerValue == (int)BuiltInCategory.OST_Walls)
            {
                Dictionary<string, Room> adjacentRooms = GeometryUtils.GetAdjacentRooms(hostElement, notch, activeView);

                // Вектор поиска зависит от типа вида
                XYZ searchDir = isPlan ? (hostElement as Wall).Orientation : activeView.RightDirection;
                List<BuiltInCategory> wallCat = new List<BuiltInCategory> { BuiltInCategory.OST_Walls };
                List<Element> finishes = GeometryUtils.GetFinishingElements(hostElement, notch, activeView, searchDir, 1.5, wallCat);

                if (adjacentRooms.Count == 2)
                {
                    tagIndex = "F";
                    var tags = GetFinishTags(finishes, "W");
                    tagB = tags.tagB;
                    tagC = tags.tagC;
                }
                else if (adjacentRooms.Count == 1)
                {
                    XYZ pt = ((LocationPoint)notch.Location).Point;
                    tagIndex = pt.Z > 0 ? "Fex" : "Ff";

                    foreach (Element finish in finishes)
                    {
                        string comment = GeometryUtils.GetTypeParameterValue(finish, BuiltInParameter.ALL_MODEL_TYPE_COMMENTS);
                        string mark = GeometryUtils.GetTypeParameterValue(finish, BuiltInParameter.ALL_MODEL_TYPE_MARK);

                        if (comment.StartsWith("W")) tagC = mark; // Внутренняя (с W)
                        else tagB = mark; // Фасад (без W)
                    }
                }
                else return string.Empty;
            }
            // --- ОБРАБОТКА КОЛОНН (Общая логика для Плана и Разреза) ---
            else if (hostElement.Category.Id.IntegerValue == (int)BuiltInCategory.OST_StructuralColumns)
            {
                tagIndex = "F";
                XYZ searchDir = isPlan ? notch.FacingOrientation.CrossProduct(XYZ.BasisZ).Normalize() : activeView.RightDirection;
                List<BuiltInCategory> wallCat = new List<BuiltInCategory> { BuiltInCategory.OST_Walls };

                List<Element> finishes = GeometryUtils.GetFinishingElements(hostElement, notch, activeView, searchDir, 1.5, wallCat);
                var tags = GetFinishTags(finishes, "W");

                tagB = tags.tagB;
                tagC = tags.tagC;
            }
            // --- ОБРАБОТКА ПЕРЕКРЫТИЙ (Только для Разрезов) ---
            else if (isSection && hostElement.Category.Id.IntegerValue == (int)BuiltInCategory.OST_Floors)
            {
                Dictionary<string, Room> adjacentRooms = GeometryUtils.GetAdjacentRooms(hostElement, notch, activeView);
                bool hasTop = adjacentRooms.ContainsKey("Top");
                bool hasBottom = adjacentRooms.ContainsKey("Bottom");

                List<BuiltInCategory> finishCat = new List<BuiltInCategory> { BuiltInCategory.OST_Floors, BuiltInCategory.OST_Ceilings, BuiltInCategory.OST_Roofs };
                List<Element> finishes = GeometryUtils.GetFinishingElements(hostElement, notch, activeView, XYZ.BasisZ, 1.5, finishCat);

                if (hasTop && hasBottom)
                {
                    tagIndex = "P";
                    foreach (Element finish in finishes)
                    {
                        string comment = GeometryUtils.GetTypeParameterValue(finish, BuiltInParameter.ALL_MODEL_TYPE_COMMENTS);
                        if (comment.StartsWith("FL")) tagB = GeometryUtils.GetTypeParameterValue(finish, BuiltInParameter.ALL_MODEL_TYPE_MARK);
                        else if (comment.StartsWith("C")) tagC = GeometryUtils.GetTypeParameterValue(finish, BuiltInParameter.ALL_MODEL_TYPE_MARK);
                    }
                }
                else if (hasTop && !hasBottom)
                {
                    tagIndex = "Pf";
                    foreach (Element finish in finishes)
                    {
                        string comment = GeometryUtils.GetTypeParameterValue(finish, BuiltInParameter.ALL_MODEL_TYPE_COMMENTS);
                        if (comment.StartsWith("FL")) tagB = GeometryUtils.GetTypeParameterValue(finish, BuiltInParameter.ALL_MODEL_TYPE_MARK);
                        else tagC = GeometryUtils.GetTypeParameterValue(finish, BuiltInParameter.ALL_MODEL_TYPE_MARK); // Изоляция
                    }
                }
                else if (!hasTop && hasBottom)
                {
                    tagIndex = "T";
                    foreach (Element finish in finishes)
                    {
                        string comment = GeometryUtils.GetTypeParameterValue(finish, BuiltInParameter.ALL_MODEL_TYPE_COMMENTS);
                        if (comment.StartsWith("C")) tagC = GeometryUtils.GetTypeParameterValue(finish, BuiltInParameter.ALL_MODEL_TYPE_MARK);
                        else tagB = GeometryUtils.GetTypeParameterValue(finish, BuiltInParameter.ALL_MODEL_TYPE_MARK); // Кровля
                    }
                }
                else
                {
                    tagIndex = "Fex";
                }
            }
            return $"{tagIndex}{tagA}.{tagB}.{tagC}";
        }

        /// <summary>
        /// Вспомогательный метод для сортировки и присвоения марок отделки (tagB, tagC)
        /// </summary>
        private (string tagB, string tagC) GetFinishTags(List<Element> finishes, string commentPrefix)
        {
            var marks = finishes
                .Where(f => GeometryUtils.GetTypeParameterValue(f, BuiltInParameter.ALL_MODEL_TYPE_COMMENTS).StartsWith(commentPrefix))
                .Select(f => GeometryUtils.GetTypeParameterValue(f, BuiltInParameter.ALL_MODEL_TYPE_MARK))
                .OrderBy(m => m)
                .ToList();

            if (marks.Count == 1) return ("0", marks[0]);
            if (marks.Count >= 2) return (marks[0], marks[1]);
            return ("0", "0");
        }

        public class NotchSelectionFilter : ISelectionFilter
        {
            private ElementId _familyId;

            public NotchSelectionFilter(ElementId familyId)
            {
                _familyId = familyId;
            }

            public bool AllowElement(Element elem)
            {
                return elem is FamilyInstance fi && fi.Symbol.Family.Id == _familyId;
            }

            public bool AllowReference(Reference reference, XYZ position)
            {
                return false;
            }
        }
    }
}


