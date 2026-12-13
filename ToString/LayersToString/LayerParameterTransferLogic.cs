using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;

namespace PaksPlugin
{
    public class LayerParameterTransferLogic : IDataTransferLogic
    {
        private readonly UIDocument _uidoc;
        private readonly Document _doc;

        public LayerParameterTransferLogic(UIDocument uidoc)
        {
            _uidoc = uidoc;
            _doc = uidoc.Document;
        }

        public int ApplyMappings(TransferOptions options)
        {
            int updatedCount = 0;

            // Достаем значения из объекта настроек
            string separator = options.Separator;
            string placeholder = options.Placeholder;
            string variableSymbol = options.Variable;
            Dictionary<string, string> mappings = options.Mappings;

            using (Transaction t = new Transaction(_doc, "Обновление множественных параметров"))
            {
                t.Start();

                var categories = new List<BuiltInCategory> {
                    BuiltInCategory.OST_Walls,
                    BuiltInCategory.OST_Floors,
                    BuiltInCategory.OST_Roofs,
                    BuiltInCategory.OST_Ceilings
                };

                TaskDialog td = new TaskDialog("Выбор элементов")
                {
                    MainInstruction = "Где обработать многослойные элементы?",
                    CommonButtons = TaskDialogCommonButtons.Cancel
                };
                td.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Во всем проекте");
                td.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "На текущем активном виде");
                td.AddCommandLink(TaskDialogCommandLinkId.CommandLink3, "Выбрать вручную");

                TaskDialogResult tdRes = td.Show();
                IList<Element> targetElements = new List<Element>();

                if (tdRes == TaskDialogResult.CommandLink1)
                {
                    targetElements = new FilteredElementCollector(_doc)
                        .WherePasses(new ElementMulticategoryFilter(categories))
                        .WhereElementIsNotElementType()
                        .ToElements();
                }
                else if (tdRes == TaskDialogResult.CommandLink2)
                {
                    targetElements = new FilteredElementCollector(_doc, _doc.ActiveView.Id)
                        .WherePasses(new ElementMulticategoryFilter(categories))
                        .WhereElementIsNotElementType()
                        .ToElements();
                }
                else if (tdRes == TaskDialogResult.CommandLink3)
                {
                    try
                    {
                        var refs = _uidoc.Selection.PickObjects(ObjectType.Element, new MultilayerCategorySelectionFilter(), "Выберите многослойные конструкции");
                        foreach (var r in refs) targetElements.Add(_doc.GetElement(r));
                    }
                    catch (Autodesk.Revit.Exceptions.OperationCanceledException)
                    {
                        return 0;
                    }
                }
                else
                {
                    return 0;
                }

                if (!targetElements.Any()) return 0;

                // Коллекция для отслеживания уже обработанных типоразмеров, 
                // чтобы не перезаписывать параметры типа для каждого экземпляра
                HashSet<ElementId> processedTypes = new HashSet<ElementId>();

                foreach (Element elem in targetElements)
                {
                    if (!(elem is HostObject hostObj)) continue;

                    ElementType type = _doc.GetElement(elem.GetTypeId()) as ElementType;
                    if (type == null) continue;

                    CompoundStructure structure = null;
                    if (type is HostObjAttributes hostType)
                    {
                        structure = hostType.GetCompoundStructure();
                    }

                    if (structure == null) continue;

                    var layers = structure.GetLayers();

                    // Получаем индекс переменного слоя (-1, если такого нет)
                    int variableLayerIndex = structure.VariableLayerIndex;

                    foreach (var kvp in mappings)
                    {
                        string sourceParamName = kvp.Key;
                        string targetParamName = kvp.Value;

                        List<string> layerValues = new List<string>();

                        // Весь огромный блок if/else заменился одной строкой вызова помощника
                        for (int i = 0; i < layers.Count; i++)
                        {
                            layerValues.Add(GetLayerValue(elem, layers[i], i, variableLayerIndex, sourceParamName, placeholder, variableSymbol));
                        }

                        string combinedValue = string.Join(separator, layerValues);

                        // Сначала ищем доступный для записи параметр у экземпляра
                        Parameter targetParam = elem.GetParameters(targetParamName).FirstOrDefault(p => !p.IsReadOnly);
                        if (targetParam != null)
                        {
                            if (targetParam.Set(combinedValue)) updatedCount++;
                        }
                        else
                        {
                            // Если у экземпляра нет, ищем у типа
                            if (!processedTypes.Contains(type.Id))
                            {
                                Parameter typeTargetParam = type.GetParameters(targetParamName).FirstOrDefault(p => !p.IsReadOnly);
                                if (typeTargetParam != null)
                                {
                                    if (typeTargetParam.Set(combinedValue)) updatedCount++;
                                }
                            }
                        }
                    }

                    processedTypes.Add(type.Id);
                }
                t.Commit();
            }
            return updatedCount;
        }

        private string GetLayerValue(Element elem, CompoundStructureLayer layer, int layerIndex, int variableLayerIndex, string sourceParamName, string placeholder, string variableSymbol)
        {
            Material mat = _doc.GetElement(layer.MaterialId) as Material;

            if (sourceParamName.Equals("Толщина", StringComparison.OrdinalIgnoreCase))
            {
                if (layerIndex == variableLayerIndex) return variableSymbol;

                double widthMm = UnitUtils.ConvertFromInternalUnits(layer.Width, UnitTypeId.Millimeters);
                return Math.Round(widthMm, 1).ToString();
            }

            if (sourceParamName.Equals("Объем", StringComparison.OrdinalIgnoreCase))
            {
                if (mat == null) return placeholder;

                if (layerIndex == variableLayerIndex)
                {
                    double volM3 = UnitUtils.ConvertFromInternalUnits(elem.GetMaterialVolume(mat.Id), UnitTypeId.CubicMeters);
                    return Math.Round(volM3, 2).ToString();
                }

                Parameter areaParam = elem.get_Parameter(BuiltInParameter.HOST_AREA_COMPUTED);
                if (areaParam != null && areaParam.HasValue)
                {
                    double areaInternal = areaParam.AsDouble();
                    double layerVolInternal = areaInternal * layer.Width;
                    double layerVolM3 = UnitUtils.ConvertFromInternalUnits(layerVolInternal, UnitTypeId.CubicMeters);
                    return Math.Round(layerVolM3, 2).ToString();
                }

                double fallbackVolM3 = UnitUtils.ConvertFromInternalUnits(elem.GetMaterialVolume(mat.Id), UnitTypeId.CubicMeters);
                return Math.Round(fallbackVolM3, 2).ToString();
            }

            if (mat != null)
            {
                Parameter p = mat.GetParameters(sourceParamName).FirstOrDefault(param => param.HasValue) ?? mat.LookupParameter(sourceParamName);
                if (p != null && p.HasValue)
                {
                    string val = p.AsValueString() ?? p.AsString();
                    return string.IsNullOrWhiteSpace(val) ? placeholder : val;
                }
            }

            return placeholder;
        }
    }
    public class MultilayerCategorySelectionFilter : ISelectionFilter
    {
        public bool AllowElement(Element elem)
        {
            if (elem.Category == null) return false;

            BuiltInCategory bic = (BuiltInCategory)elem.Category.Id.IntegerValue;
            return bic == BuiltInCategory.OST_Walls ||
                   bic == BuiltInCategory.OST_Floors ||
                   bic == BuiltInCategory.OST_Roofs ||
                   bic == BuiltInCategory.OST_Ceilings;
        }

        public bool AllowReference(Reference reference, XYZ position) => false;
    }
}

