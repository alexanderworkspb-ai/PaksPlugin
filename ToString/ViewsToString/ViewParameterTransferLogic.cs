using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace PaksPlugin
{
    public class ViewParameterTransferLogic : IDataTransferLogic
    {
        private readonly UIDocument _uidoc;
        private readonly Document _doc;

        public ViewParameterTransferLogic(UIDocument uidoc)
        {
            _uidoc = uidoc;
            _doc = uidoc.Document;
        }

        public int ApplyMappings(TransferOptions options)
        {
            // 1. Выбор листов через TaskDialog
            List<ViewSheet> sheetsToProcess = new List<ViewSheet>();
            var allSheets = new FilteredElementCollector(_doc)
                .OfCategory(BuiltInCategory.OST_Sheets)
                .WhereElementIsNotElementType()
                .Cast<ViewSheet>()
                .OrderBy(s => s.SheetNumber)
                .ToList();

            TaskDialog td = new TaskDialog("Выбор листов")
            {
                MainInstruction = "Выберите листы для обработки",
                CommonButtons = TaskDialogCommonButtons.Cancel
            };
            td.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Все листы в проекте");
            td.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "Только текущий активный лист");

            TaskDialogResult tdRes = td.Show();

            if (tdRes == TaskDialogResult.CommandLink1)
            {
                sheetsToProcess = allSheets;
            }
            else if (tdRes == TaskDialogResult.CommandLink2)
            {
                if (_doc.ActiveView is ViewSheet activeSheet)
                {
                    sheetsToProcess.Add(activeSheet);
                }
                else
                {
                    TaskDialog.Show("Ошибка", "Текущий активный вид не является листом. Операция отменена.");
                    return 0;
                }
            }
            else
            {
                return 0;
            }

            if (!sheetsToProcess.Any()) return 0;
            int updatedCount = 0;

            // 2. Транзакция и запись данных
            using (Transaction t = new Transaction(_doc, "ViewsToString: Заполнение параметров листов"))
            {
                t.Start();

                foreach (ViewSheet sheet in sheetsToProcess)
                {
                    var viewports = sheet.GetAllViewports()
                        .Select(id => _doc.GetElement(id) as Viewport)
                        .Where(vp => vp != null);

                    if (!viewports.Any()) continue;

                    var viewDataList = viewports.Select(vp => new
                    {
                        Viewport = vp,
                        View = _doc.GetElement(vp.ViewId) as View,
                        DetailNumber = vp.get_Parameter(BuiltInParameter.VIEWPORT_DETAIL_NUMBER)?.AsString() ?? ""
                    })
                    .Where(x => x.View != null && x.View.ViewType != ViewType.Legend)
                    .OrderBy(x => NormalizeStringForSorting(x.DetailNumber))
                    .ToList();

                    if (!viewDataList.Any()) continue; 

                    foreach (var kvp in options.Mappings)
                    {
                        string sourceParamName = kvp.Key;
                        string targetParamName = kvp.Value;

                        List<string> values = new List<string>();

                        foreach (var vData in viewDataList)
                        {
                            Parameter sourceParam = vData.View.LookupParameter(sourceParamName);
                            if (sourceParam != null && sourceParam.HasValue)
                            {
                                string val = sourceParam.AsValueString() ?? sourceParam.AsString();
                                if (!string.IsNullOrWhiteSpace(val))
                                {
                                    values.Add(val);
                                }
                            }
                        }

                        var uniqueValues = values.Distinct().ToList();
                        string finalString = uniqueValues.Any()
                            ? string.Join(options.Separator, uniqueValues)
                            : options.Placeholder;

                        Parameter targetParam = sheet.LookupParameter(targetParamName);
                        if (targetParam != null && !targetParam.IsReadOnly)
                        {
                            if (targetParam.Set(finalString))
                            {
                                updatedCount++;
                            }
                        }
                    }
                }
                t.Commit();
            }
            return updatedCount;
        }

        private string NormalizeStringForSorting(string input)
        {
            if (string.IsNullOrEmpty(input)) return string.Empty;
            return Regex.Replace(input, @"\d+", m => m.Value.PadLeft(10, '0'));
        }
    }
}

