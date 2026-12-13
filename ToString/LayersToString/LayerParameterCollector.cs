using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace PaksPlugin
{
    public class LayerParameterCollector : IParameterProvider
    {
        private readonly Document _doc;

        public LayerParameterCollector(Document doc)
        {
            _doc = doc;
        }

        /// <summary>
        /// Получает список всех текстовых пользовательских параметров, привязанных к многослойным категориям.
        /// </summary>
        public List<string> GetTargetParameters()
        {
            List<string> targetParameters = new List<string>();
            BindingMap bindings = _doc.ParameterBindings;
            DefinitionBindingMapIterator it = bindings.ForwardIterator();

            var validCategories = new List<BuiltInCategory>
            {
                BuiltInCategory.OST_Walls,
                BuiltInCategory.OST_Floors,
                BuiltInCategory.OST_Roofs,
                BuiltInCategory.OST_Ceilings
            };

            while (it.MoveNext())
            {
                Definition def = it.Key;
                ElementBinding binding = it.Current as ElementBinding;

                // В Revit 2022 проверка на тип данных "Текст"
                if (binding != null && def.GetDataType() == SpecTypeId.String.Text)
                {
                    bool isBoundToTargetCategories = binding.Categories.Cast<Category>()
                        .Any(c => validCategories.Contains((BuiltInCategory)c.Id.IntegerValue));

                    if (isBoundToTargetCategories)
                    {
                        targetParameters.Add(def.Name);
                    }
                }
            }
            return targetParameters.Distinct().OrderBy(n => n).ToList();
        }

        /// <summary>
        /// Получает список системных и пользовательских параметров из всех материалов проекта.
        /// </summary>
        public List<string> GetSourceParameters()
        {
            // Используем HashSet для мгновенной проверки уникальности
            HashSet<string> uniqueParams = new HashSet<string> { "Толщина", "Объем" };

            FilteredElementCollector materials = new FilteredElementCollector(_doc)
                .OfClass(typeof(Material));

            foreach (Material mat in materials)
            {
                foreach (Parameter param in mat.Parameters)
                {
                    if (param.HasValue)
                    {
                        // HashSet.Add вернет false, если элемент уже есть, это избавляет от Contains()
                        uniqueParams.Add(param.Definition.Name);
                    }
                }
            }
            return uniqueParams.OrderBy(n => n).ToList();
        }
    }
}

