using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace PaksPlugin
{
    public class ViewParameterCollector : IParameterProvider
    {
        private readonly Document _doc;

        public ViewParameterCollector(Document doc)
        {
            _doc = doc;
        }

        public List<string> GetSourceParameters()
        {
            var allViews = new FilteredElementCollector(_doc)
                .OfCategory(BuiltInCategory.OST_Views)
                .WhereElementIsNotElementType()
                .Cast<View>()
                .Where(v => !v.IsTemplate);

            HashSet<string> sourceParamNames = new HashSet<string>();
            foreach (var view in allViews)
            {
                foreach (Parameter p in view.Parameters)
                {
                    sourceParamNames.Add(p.Definition.Name);
                }
            }
            return sourceParamNames.OrderBy(n => n).ToList();
        }

        public List<string> GetTargetParameters()
        {
            var allSheets = new FilteredElementCollector(_doc)
                .OfCategory(BuiltInCategory.OST_Sheets)
                .WhereElementIsNotElementType()
                .Cast<ViewSheet>();

            HashSet<string> targetParamNames = new HashSet<string>();
            foreach (var sheet in allSheets)
            {
                foreach (Parameter p in sheet.Parameters)
                {
                    if (!p.IsReadOnly)
                    {
                        targetParamNames.Add(p.Definition.Name);
                    }
                }
            }
            return targetParamNames.OrderBy(n => n).ToList();
        }
    }
}

