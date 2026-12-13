using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using System;
using System.Collections.Generic;
using System.Linq;

namespace PaksPlugin
{
    public static class GeometryUtils
    {
        /// <summary>
        /// Вычисляет проекцию точки на плоскость вида (с учетом CutPlane для планов)
        /// </summary>
        public static XYZ GetProjectedPoint(FamilyInstance notch, View activeView)
        {
            Document doc = notch.Document;
            XYZ rawPt = ((LocationPoint)notch.Location).Point;

            // Проецируем точку на плоскость вида через скалярное произведение
            XYZ pt = rawPt - (rawPt - activeView.Origin).DotProduct(activeView.ViewDirection) * activeView.ViewDirection;

            if (activeView is ViewPlan viewPlan)
            {
                PlanViewRange viewRange = viewPlan.GetViewRange();
                Level cutLevel = doc.GetElement(viewRange.GetLevelId(PlanViewPlane.CutPlane)) as Level;
                if (cutLevel != null)
                {
                    double cutPlaneZ = cutLevel.Elevation + viewRange.GetOffset(PlanViewPlane.CutPlane);
                    pt = new XYZ(pt.X, pt.Y, cutPlaneZ);
                }
            }
            return pt;
        }

        public static Element GetHostElement(FamilyInstance notch, View activeView)
        {
            Document doc = notch.Document;
            XYZ pt = GetProjectedPoint(notch, activeView);

            // Создаем микро-BoundingBox (1 мм в обе стороны)
            double d = 1.0 / 304.8;
            Outline outline = new Outline(
                new XYZ(pt.X - d, pt.Y - d, pt.Z - d),
                new XYZ(pt.X + d, pt.Y + d, pt.Z + d));

            BoundingBoxIntersectsFilter bbFilter = new BoundingBoxIntersectsFilter(outline);

            // Фильтр для несущих стен (WALL_STRUCTURAL_USAGE_PARAM > 0)
            ElementFilter wallCat = new ElementCategoryFilter(BuiltInCategory.OST_Walls);
            ElementFilter wallStruct = new ElementParameterFilter(ParameterFilterRuleFactory.CreateGreaterRule(new ElementId((int)BuiltInParameter.WALL_STRUCTURAL_USAGE_PARAM), 0));
            LogicalAndFilter wallFilter = new LogicalAndFilter(wallCat, wallStruct);

            // Фильтр для несущих перекрытий (FLOOR_PARAM_IS_STRUCTURAL == 1)
            ElementFilter floorCat = new ElementCategoryFilter(BuiltInCategory.OST_Floors);
            ElementFilter floorStruct = new ElementParameterFilter(ParameterFilterRuleFactory.CreateEqualsRule(new ElementId((int)BuiltInParameter.FLOOR_PARAM_IS_STRUCTURAL), 1));
            LogicalAndFilter floorFilter = new LogicalAndFilter(floorCat, floorStruct);

            // Фильтр для колонн (без доп. параметров)
            ElementFilter columnFilter = new ElementCategoryFilter(BuiltInCategory.OST_StructuralColumns);

            // Объединяем все три условия логическим ИЛИ
            LogicalOrFilter combinedFilter = new LogicalOrFilter(new List<ElementFilter> { wallFilter, floorFilter, columnFilter });

            return new FilteredElementCollector(doc, activeView.Id)
                .WherePasses(combinedFilter)
                .WherePasses(bbFilter)
                .FirstOrDefault();
        }

        public static Dictionary<string, Room> GetAdjacentRooms(Element hostElement, FamilyInstance notch, View activeView)
        {
            Dictionary<string, Room> rooms = new Dictionary<string, Room>();
            Document doc = hostElement.Document;
            XYZ pt = GetProjectedPoint(notch, activeView);
            double offset = 1.5; // Отступ ~450 мм

            Parameter phaseParam = activeView.get_Parameter(BuiltInParameter.VIEW_PHASE);
            ElementId phaseId = phaseParam != null ? phaseParam.AsElementId() : ElementId.InvalidElementId;
            Phase phase = doc.GetElement(phaseId) as Phase
                          ?? new FilteredElementCollector(doc).OfClass(typeof(Phase)).Cast<Phase>().FirstOrDefault();

            XYZ normal = XYZ.Zero;
            if (hostElement is Wall wall) normal = wall.Orientation;
            else if (hostElement is Floor) normal = XYZ.BasisZ;

            if (normal.IsAlmostEqualTo(XYZ.Zero)) return rooms;

            Room room1 = doc.GetRoomAtPoint(pt + normal * offset, phase);
            Room room2 = doc.GetRoomAtPoint(pt - normal * offset, phase);

            if (hostElement.Category.Id.IntegerValue == (int)BuiltInCategory.OST_Floors)
            {
                if (room1 != null) rooms.Add("Top", room1);
                if (room2 != null && (room1 == null || room1.Id != room2.Id)) rooms.Add("Bottom", room2);
            }
            else
            {
                if (room1 != null) rooms.Add("Side1", room1);
                if (room2 != null && (room1 == null || room1.Id != room2.Id)) rooms.Add("Side2", room2);
            }
            return rooms;
        }

        public static List<Element> GetFinishingElements(Element hostElement, FamilyInstance notch, View activeView, XYZ direction, double searchDistance, List<BuiltInCategory> categories)
        {
            Document doc = hostElement.Document;
            XYZ pt = GetProjectedPoint(notch, activeView);

            XYZ startPt = pt - direction * searchDistance;
            double extrusionLength = searchDistance * 2;
            double radius = 5.0 / 304.8;
            Plane plane = Plane.CreateByNormalAndOrigin(direction, startPt);

            Curve arc1 = Arc.Create(plane, radius, 0, Math.PI);
            Curve arc2 = Arc.Create(plane, radius, Math.PI, 2 * Math.PI);
            CurveLoop profile = new CurveLoop();
            profile.Append(arc1);
            profile.Append(arc2);

            Solid searchSolid = GeometryCreationUtilities.CreateExtrusionGeometry(new List<CurveLoop> { profile }, direction, extrusionLength);

            ElementIntersectsSolidFilter solidFilter = new ElementIntersectsSolidFilter(searchSolid);
            ElementMulticategoryFilter catFilter = new ElementMulticategoryFilter(categories);

            return new FilteredElementCollector(doc, activeView.Id)
                .WherePasses(catFilter)
                .WhereElementIsNotElementType()
                .WherePasses(solidFilter)
                .Where(e => e.Id != hostElement.Id)
                .ToList();
        }

        public static string GetTypeParameterValue(Element element, BuiltInParameter param)
        {
            if (element == null) return string.Empty;
            Document doc = element.Document;
            ElementId typeId = element.GetTypeId();

            if (typeId != ElementId.InvalidElementId)
            {
                ElementType elementType = doc.GetElement(typeId) as ElementType;
                Parameter p = elementType?.get_Parameter(param);
                if (p != null && p.HasValue) return p.AsString() ?? string.Empty;
            }
            return string.Empty;
        }

        //public static List<Element> GetColumnFinishingWalls(Element column, View activeView)
        //{
        //    Document doc = column.Document;
        //    BoundingBoxXYZ bb = column.get_BoundingBox(activeView);
        //    if (bb == null) return new List<Element>();

        //    double tol = 150.0 / 304.8;
        //    Outline outline = new Outline(bb.Min - new XYZ(tol, tol, tol), bb.Max + new XYZ(tol, tol, tol));
        //    BoundingBoxIntersectsFilter bbFilter = new BoundingBoxIntersectsFilter(outline);

        //    return new FilteredElementCollector(doc, activeView.Id)
        //        .OfCategory(BuiltInCategory.OST_Walls)
        //        .WhereElementIsNotElementType()
        //        .WherePasses(bbFilter)
        //        .ToList();
        //}
    }
}
