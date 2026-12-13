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
    [Regeneration(RegenerationOption.Manual)]
    public class FinishingCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIApplication uiapp = commandData.Application;
            UIDocument uidoc = uiapp.ActiveUIDocument;
            Document doc = uidoc.Document;

            try
            {
                List<Room> selectedRooms = GetRoomsFromUser(uidoc, doc);

                if (selectedRooms == null || selectedRooms.Count == 0)
                {
                    return Result.Cancelled;
                }

                FinishingWindow window = new FinishingWindow(doc, selectedRooms);
                window.ShowDialog();

                if (window.IsCancelled)
                {
                    return Result.Cancelled;
                }

                FinishingSettings settings = window.CurrentSettings;
                GenerationReport report;

                // Единоразовое кэширование типов
                FinishingCache cache = new FinishingCache(doc);

                using (Transaction t = new Transaction(doc, "Генерация отделки"))
                {
                    t.Start();
                    report = FinishingGenerator.Generate(doc, selectedRooms, settings, cache);
                    t.Commit();
                }

                ShowReportDialog(report);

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

        private void ShowReportDialog(GenerationReport report)
        {
            string resultMsg = $"Успешно сгенерировано:\nПолов: {report.FloorsCreated}\nПотолков: {report.CeilingsCreated}\nСтен: {report.WallsCreated}";

            if (report.Errors.Any())
            {
                resultMsg += "\n\nОшибки и предупреждения:\n" + string.Join("\n", report.Errors.Take(15));
                if (report.Errors.Count > 15)
                    resultMsg += $"\n\n...и еще {report.Errors.Count - 15} ошибок.";
            }

            TaskDialog.Show("Отчет PaksFinishing", resultMsg);
        }

        private List<Room> GetRoomsFromUser(UIDocument uidoc, Document doc)
        {
            List<Room> rooms = new List<Room>();

            TaskDialog selectionDialog = new TaskDialog("Выбор помещений");
            selectionDialog.MainInstruction = "Выберите помещения:";
            selectionDialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Все помещения на активном виде");
            selectionDialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "Выбрать вручную");
            selectionDialog.CommonButtons = TaskDialogCommonButtons.Cancel;

            TaskDialogResult tResult = selectionDialog.Show();

            if (tResult == TaskDialogResult.CommandLink1)
            {
                rooms = new FilteredElementCollector(doc, doc.ActiveView.Id)
                    .OfCategory(BuiltInCategory.OST_Rooms)
                    .WhereElementIsNotElementType()
                    .Cast<Room>()
                    .Where(r => r.Area > 0)
                    .ToList();

                if (rooms.Count == 0)
                {
                    TaskDialog.Show("Ошибка", "На текущем виде нет ни одного размещенного помещения.");
                }
            }
            else if (tResult == TaskDialogResult.CommandLink2)
            {
                IList<Reference> refs = uidoc.Selection.PickObjects(
                    ObjectType.Element,
                    new RoomSelectionFilter(),
                    "Выберите помещения и нажмите 'Готово' (Finish) на панели параметров");

                foreach (Reference r in refs)
                {
                    if (doc.GetElement(r) is Room room && room.Area > 0)
                    {
                        rooms.Add(room);
                    }
                }
            }
            return rooms;
        }
    }

    public class RoomSelectionFilter : ISelectionFilter
    {
        public bool AllowElement(Element elem)
        {
            return elem.Category != null && elem.Category.Id.IntegerValue == (int)BuiltInCategory.OST_Rooms;
        }

        public bool AllowReference(Reference reference, XYZ position)
        {
            return false;
        }
    }
}
