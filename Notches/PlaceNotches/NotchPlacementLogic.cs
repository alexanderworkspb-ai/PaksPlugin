using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;

namespace PaksPlugin
{
    public class NotchStats
    {
        public int Placed { get; set; } = 0;
        public int Skipped { get; set; } = 0;
        public int Errors { get; set; } = 0;

        public void Add(NotchStats other)
        {
            Placed += other.Placed;
            Skipped += other.Skipped;
            Errors += other.Errors;
        }
    }

    public static class NotchPlacementLogic
    {
        // Константы, чтобы избавиться от магических чисел в коде
        private const double CUTTER_OFFSET = 0.003;
        private const double CUTTER_THICKNESS = 0.006;
        private const double MAX_RANGE_PLAN = 10000.0;
        private const double MAX_RANGE_SECTION = 1000.0;
        private const double MIN_SEGMENT_LENGTH = 0.01;
        private const double JOIN_PARAM_OFFSET = 0.05;
        private const double MAX_PROJ_DISTANCE = 2.0;

        private static List<NotchData> GetExistingNotches(Document doc, View view, FamilySymbol symbol)
        {
            var notches = new List<NotchData>();
            var elements = new FilteredElementCollector(doc, view.Id)
                .OfCategory(BuiltInCategory.OST_GenericAnnotation)
                .WhereElementIsNotElementType()
                .Cast<FamilyInstance>()
                .Where(f => f.Symbol.Family.Id == symbol.Family.Id);

            foreach (var f in elements)
            {
                if (f.Location is LocationPoint lp)
                {
                    // Получаем угол засечки строго в системе координат текущего вида
                    Transform t = f.GetTransform();
                    double angle = Math.Atan2(t.BasisX.DotProduct(view.UpDirection), t.BasisX.DotProduct(view.RightDirection));

                    notches.Add(new NotchData { Point = lp.Point, Angle = angle });
                }
            }
            return notches;
        }

        private static bool TryPlaceNotch(Document doc, View view, FamilySymbol symbol, XYZ point, double angle, List<NotchData> existingNotches, double joinTolerance, NotchStats stats)
        {
            // Переводим новую точку в координаты вида и сплющиваем по Z
            XYZ ptLocal = GeometryUtils.ToLocal(point, view);
            ptLocal = new XYZ(ptLocal.X, ptLocal.Y, 0);

            foreach (var ext in existingNotches)
            {
                // Переводим существующую точку в координаты вида и сплющиваем по Z
                XYZ locLocal = GeometryUtils.ToLocal(ext.Point, view);
                locLocal = new XYZ(locLocal.X, locLocal.Y, 0);

                if (locLocal.DistanceTo(ptLocal) <= joinTolerance)
                {
                    // Проверяем угол. Если углы разные (крест на колонне), то это не дубликат
                    double diff = Math.Abs(ext.Angle - angle) % Math.PI;
                    if (diff > Math.PI / 2) diff = Math.PI - diff; // Нормализуем до 0..90 градусов

                    if (diff < 0.1) // Разница меньше ~5 градусов (совпадающие засечки)
                    {
                        stats.Skipped++;
                        return false;
                    }
                }
            }

            try
            {
                FamilyInstance notch = doc.Create.NewFamilyInstance(point, symbol, view);
                RotateNotch(doc, view, notch, point, angle);
                // Добавляем только что созданную засечку в список проверки
                existingNotches.Add(new NotchData { Point = point, Angle = angle });
                stats.Placed++;
                return true;
            }
            catch
            {
                stats.Errors++;
                return false;
            }
        }

        // Вспомогательный метод для создания резака на плане
        private static Solid CreatePlanCutterSolid(double globalCutPlaneZ)
        {
            XYZ p1 = new XYZ(-MAX_RANGE_PLAN, -MAX_RANGE_PLAN, globalCutPlaneZ - CUTTER_OFFSET);
            XYZ p2 = new XYZ(MAX_RANGE_PLAN, -MAX_RANGE_PLAN, globalCutPlaneZ - CUTTER_OFFSET);
            XYZ p3 = new XYZ(MAX_RANGE_PLAN, MAX_RANGE_PLAN, globalCutPlaneZ - CUTTER_OFFSET);
            XYZ p4 = new XYZ(-MAX_RANGE_PLAN, MAX_RANGE_PLAN, globalCutPlaneZ - CUTTER_OFFSET);

            CurveLoop cutterLoop = CurveLoop.Create(new List<Curve> {
                Line.CreateBound(p1, p2), Line.CreateBound(p2, p3),
                Line.CreateBound(p3, p4), Line.CreateBound(p4, p1)
            });
            return GeometryCreationUtilities.CreateExtrusionGeometry(new List<CurveLoop> { cutterLoop }, XYZ.BasisZ, CUTTER_THICKNESS);
        }

        // Вспомогательный метод для создания резака на разрезе
        private static Solid CreateSectionCutterSolid(View view)
        {
            XYZ p1 = GeometryUtils.FromLocal(new XYZ(-MAX_RANGE_SECTION, -MAX_RANGE_SECTION, -CUTTER_OFFSET), view);
            XYZ p2 = GeometryUtils.FromLocal(new XYZ(MAX_RANGE_SECTION, -MAX_RANGE_SECTION, -CUTTER_OFFSET), view);
            XYZ p3 = GeometryUtils.FromLocal(new XYZ(MAX_RANGE_SECTION, MAX_RANGE_SECTION, -CUTTER_OFFSET), view);
            XYZ p4 = GeometryUtils.FromLocal(new XYZ(-MAX_RANGE_SECTION, MAX_RANGE_SECTION, -CUTTER_OFFSET), view);

            CurveLoop cutterLoop = CurveLoop.Create(new List<Curve> {
                Line.CreateBound(p1, p2), Line.CreateBound(p2, p3),
                Line.CreateBound(p3, p4), Line.CreateBound(p4, p1)
            });
            return GeometryCreationUtilities.CreateExtrusionGeometry(new List<CurveLoop> { cutterLoop }, view.ViewDirection, CUTTER_THICKNESS);
        }

        public static NotchStats PlaceOnWallsInPlan(Document doc, View view, FamilySymbol symbol, double minSegmentLength, double mergeTolerance)
        {
            NotchStats stats = new NotchStats();
            List<NotchData> rawNotches = new List<NotchData>();

            using (Transaction t = new Transaction(doc, "PlaceOnWallsInPlan"))
            {
                t.Start();
                if (!symbol.IsActive) symbol.Activate();

                List<NotchData> existingNotches = GetExistingNotches(doc, view, symbol);

                PlanViewRange viewRange = (view as ViewPlan).GetViewRange();
                ElementId cutLevelId = viewRange.GetLevelId(PlanViewPlane.CutPlane);
                Level cutLevel = doc.GetElement(cutLevelId) as Level ?? doc.GetElement(view.GenLevel.Id) as Level;
                double cutPlaneOffset = viewRange.GetOffset(PlanViewPlane.CutPlane);
                double globalCutPlaneZ = cutLevel.Elevation + cutPlaneOffset;

                Solid cutter = CreatePlanCutterSolid(globalCutPlaneZ);
                Options opt = new Options { DetailLevel = ViewDetailLevel.Coarse };

                var wallsInView = new FilteredElementCollector(doc, view.Id)
                    .OfClass(typeof(Wall))
                    .WhereElementIsNotElementType()
                    .Cast<Wall>()
                    .Where(w => w.StructuralUsage != Autodesk.Revit.DB.Structure.StructuralWallUsage.NonBearing)
                    .ToList();

                foreach (Wall activeWall in wallsInView)
                {
                    if (activeWall.IsStackedWall) continue;
                    if (activeWall.CrossSection != WallCrossSection.Vertical) continue;
                    if (activeWall.WallType.Kind == WallKind.Curtain) continue;

                    LocationCurve wallLocCurve = activeWall.Location as LocationCurve;
                    if (wallLocCurve == null) continue;

                    Curve baseCurve = wallLocCurve.Curve;

                    // 3. Извлекаем чистую геометрию через новый метод расширения (код стал короче)
                    Solid wallSolid = activeWall.GetLargestSolid(opt);
                    if (wallSolid == null) continue;

                    // 4. Выполняем булево пересечение
                    Solid cutResult = null;
                    try
                    {
                        cutResult = BooleanOperationsUtils.ExecuteBooleanOperation(wallSolid, cutter, BooleanOperationsType.Intersect);
                    }
                    catch (Autodesk.Revit.Exceptions.InvalidOperationException ex)
                    {
                        Debug.WriteLine($"Ошибка булевой операции для стены {activeWall.Id}: {ex.Message}");
                        continue;
                    }

                    if (cutResult == null || cutResult.Volume <= 0.001) continue;

                    // 5. Проецируем разрезанные куски на ось стены
                    List<Tuple<double, double>> wallSegments = new List<Tuple<double, double>>();
                    IList<Solid> lumps = SolidUtils.SplitVolumes(cutResult);

                    foreach (Solid lump in lumps)
                    {
                        double segMinT = double.MaxValue;
                        double segMaxT = double.MinValue;
                        bool validLump = false;

                        foreach (Face face in lump.Faces)
                        {
                            Mesh mesh = face.Triangulate();
                            if (mesh != null)
                            {
                                foreach (XYZ vertex in mesh.Vertices)
                                {
                                    IntersectionResult ir = baseCurve.Project(vertex);
                                    if (ir != null)
                                    {
                                        if (ir.Parameter < segMinT) segMinT = ir.Parameter;
                                        if (ir.Parameter > segMaxT) segMaxT = ir.Parameter;
                                        validLump = true;
                                    }
                                }
                            }
                        }

                        if (validLump && (segMaxT - segMinT) > MIN_SEGMENT_LENGTH)
                        {
                            wallSegments.Add(new Tuple<double, double>(segMinT, segMaxT));
                        }
                    }

                    wallSegments = wallSegments.OrderBy(x => x.Item1).ToList();
                    if (wallSegments.Count == 0) continue;

                    // 6. Ищем пересечения с примыкающими стенами
                    List<double> allJoinParams = new List<double>();
                    XYZ actStartLocal = GeometryUtils.ToLocal(baseCurve.GetEndPoint(0), view);

                    foreach (Wall otherWall in wallsInView)
                    {
                        if (otherWall.Id == activeWall.Id) continue;
                        LocationCurve otherLoc = otherWall.Location as LocationCurve;
                        if (otherLoc == null) continue;

                        XYZ othStartLocal = GeometryUtils.ToLocal(otherLoc.Curve.GetEndPoint(0), view);
                        XYZ localTranslation = new XYZ(0, 0, actStartLocal.Z - othStartLocal.Z);
                        XYZ globalTranslation = GeometryUtils.FromLocal(localTranslation, view) - GeometryUtils.FromLocal(XYZ.Zero, view);

                        Curve shiftedOtherCurve = otherLoc.Curve.CreateTransformed(Transform.CreateTranslation(globalTranslation));

                        SetComparisonResult intersectResult = baseCurve.Intersect(shiftedOtherCurve, out IntersectionResultArray irArray);
                        if (intersectResult == SetComparisonResult.Overlap && irArray != null)
                        {
                            for (int i = 0; i < irArray.Size; i++) allJoinParams.Add(irArray.get_Item(i).UVPoint.U);
                        }
                        else
                        {
                            var joinedElementIds = JoinGeometryUtils.GetJoinedElements(doc, activeWall);
                            if (joinedElementIds.Contains(otherWall.Id))
                            {
                                IntersectionResult proj1 = baseCurve.Project(shiftedOtherCurve.GetEndPoint(0));
                                IntersectionResult proj2 = baseCurve.Project(shiftedOtherCurve.GetEndPoint(1));

                                IntersectionResult bestProj = (proj1 != null && proj2 != null) ? (proj1.Distance < proj2.Distance ? proj1 : proj2) : (proj1 ?? proj2);
                                if (bestProj != null && bestProj.Distance < MAX_PROJ_DISTANCE) allJoinParams.Add(bestProj.Parameter);
                            }
                        }
                    }

                    // 7. Расставляем засечки по очищенным участкам стены
                    foreach (var wallSeg in wallSegments)
                    {
                        double segStart = wallSeg.Item1;
                        double segEnd = wallSeg.Item2;

                        List<double> localJoins = allJoinParams.Where(seg => seg > segStart + JOIN_PARAM_OFFSET && seg < segEnd - JOIN_PARAM_OFFSET).ToList();
                        List<double> segmentPoints = new List<double> { segStart };
                        segmentPoints.AddRange(localJoins);
                        segmentPoints.Add(segEnd);
                        segmentPoints = segmentPoints.Distinct().OrderBy(p => p).ToList();

                        for (int i = 0; i < segmentPoints.Count - 1; i++)
                        {
                            double po1 = segmentPoints[i];
                            double po2 = segmentPoints[i + 1];

                            if (Math.Abs(po2 - po1) < MIN_SEGMENT_LENGTH) continue;

                            Curve subCurve = baseCurve.Clone();
                            subCurve.MakeBound(po1, po2);

                            XYZ localStart = GeometryUtils.ToLocal(subCurve.GetEndPoint(0), view);
                            XYZ localEnd = GeometryUtils.ToLocal(subCurve.GetEndPoint(1), view);
                            double segmentLength2D = localStart.DistanceTo(localEnd);

                            if (segmentLength2D < minSegmentLength) continue;

                            double midT = (po1 + po2) / 2.0;
                            XYZ midPoint = baseCurve.Evaluate(midT, false);
                            XYZ globalMidPoint = GeometryUtils.FromLocal(GeometryUtils.ToLocal(midPoint, view), view);

                            Transform deriv = baseCurve.ComputeDerivatives(midT, false);
                            XYZ tangent = deriv.BasisX.Normalize();
                            double angle = Math.Atan2(tangent.DotProduct(view.UpDirection), tangent.DotProduct(view.RightDirection));

                            rawNotches.Add(new NotchData
                            {
                                Point = globalMidPoint,
                                Angle = angle + Math.PI / 2,
                                HostID = activeWall.Id,
                                SegmentLength = segmentLength2D
                            });
                        }
                    }
                }

                List<NotchData> filteredPoints = FilterPoints(doc, view, rawNotches);

                foreach (var data in filteredPoints)
                {
                    TryPlaceNotch(doc, view, symbol, data.Point, data.Angle, existingNotches, mergeTolerance, stats);
                }

                t.Commit();
            }
            return stats;
        }

        public static NotchStats PlaceOnColumnsInPlan(Document doc, View view, FamilySymbol symbol, double mergeTolerance)
        {
            NotchStats stats = new NotchStats();
            using (Transaction t = new Transaction(doc, "Размещение на колоннах"))
            {
                t.Start();
                if (!symbol.IsActive) symbol.Activate();

                List<NotchData> existingNotches = GetExistingNotches(doc, view, symbol);

                PlanViewRange viewRange = (view as ViewPlan).GetViewRange();
                ElementId cutLevelId = viewRange.GetLevelId(PlanViewPlane.CutPlane);
                Level cutLevel = doc.GetElement(cutLevelId) as Level ?? doc.GetElement(view.GenLevel.Id) as Level;
                double cutPlaneOffset = viewRange.GetOffset(PlanViewPlane.CutPlane);
                double globalCutPlaneZ = cutLevel.Elevation + cutPlaneOffset;

                Solid cutter = CreatePlanCutterSolid(globalCutPlaneZ);
                Options opt = new Options { DetailLevel = ViewDetailLevel.Coarse };

                var columnsOnView = new FilteredElementCollector(doc, view.Id)
                    .OfCategory(BuiltInCategory.OST_Columns)
                    .WhereElementIsNotElementType()
                    .ToElements();

                // Ищем несущие стены во всем проекте, а не только на текущем виде 
                // (чтобы находило пересечения, даже если стена скрыта на плане)
                var bearingWallsIds = new FilteredElementCollector(doc)
                    .OfClass(typeof(Wall))
                    .WhereElementIsNotElementType()
                    .Cast<Wall>()
                    .Where(w => w.StructuralUsage != Autodesk.Revit.DB.Structure.StructuralWallUsage.NonBearing)
                    .Select(w => w.Id)
                    .ToList();

                foreach (var column in columnsOnView)
                {
                    // 1. Проверяем наличие системного соединения элементов (Join Geometry)
                    bool isJoined = JoinGeometryUtils.GetJoinedElements(doc, column)
                        .Any(id => bearingWallsIds.Contains(id));

                    // 2. Проверяем физическое пересечение (если элементы не соединены, но накладываются)
                    bool isIntersecting = false;
                    if (!isJoined && bearingWallsIds.Count > 0)
                    {
                        isIntersecting = new FilteredElementCollector(doc, bearingWallsIds)
                            .WherePasses(new ElementIntersectsElementFilter(column))
                            .Any();
                    }

                    // Если колонна соединена с несущей стеной или пересекает её — пропускаем
                    if (isJoined || isIntersecting) continue;

                    Solid colSolid = column.GetLargestSolid(opt);
                    if (colSolid == null) continue;

                    Solid cutResult = null;

                    try
                    {
                        cutResult = BooleanOperationsUtils.ExecuteBooleanOperation(colSolid, cutter, BooleanOperationsType.Intersect);
                    }
                    catch (Autodesk.Revit.Exceptions.InvalidOperationException ex)
                    {
                        Debug.WriteLine($"Ошибка булевой операции для колонны {column.Id}: {ex.Message}");
                        continue;
                    }

                    if (cutResult == null || cutResult.Volume <= 0.001) continue;

                    double minX = double.MaxValue, maxX = double.MinValue;
                    double minY = double.MaxValue, maxY = double.MinValue;
                    bool hasVertices = false;

                    foreach (Face face in cutResult.Faces)
                    {
                        Mesh mesh = face.Triangulate();
                        if (mesh != null)
                        {
                            foreach (XYZ vertex in mesh.Vertices)
                            {
                                if (vertex.X < minX) minX = vertex.X;
                                if (vertex.X > maxX) maxX = vertex.X;
                                if (vertex.Y < minY) minY = vertex.Y;
                                if (vertex.Y > maxY) maxY = vertex.Y;
                                hasVertices = true;
                            }
                        }
                    }

                    if (!hasVertices) continue;

                    XYZ center = new XYZ((minX + maxX) / 2.0, (minY + maxY) / 2.0, globalCutPlaneZ);

                    double colAngle = 0;
                    if (column is FamilyInstance fi)
                    {
                        Transform transform = fi.GetTransform();
                        colAngle = Math.Atan2(transform.BasisX.Y, transform.BasisX.X);
                    }

                    TryPlaceNotch(doc, view, symbol, center, colAngle, existingNotches, mergeTolerance, stats);
                    TryPlaceNotch(doc, view, symbol, center, colAngle + Math.PI / 2, existingNotches, mergeTolerance, stats);
                }
                t.Commit();
            }
            return stats;
        }

        public static NotchStats PlaceOnVerticalStructures(Document doc, View view, FamilySymbol symbol, double minSegmentLength, double mergeTolerance)
        {
            NotchStats stats = new NotchStats();
            List<NotchData> rawNotches = new List<NotchData>();

            using (Transaction t = new Transaction(doc, "Размещение на вертикальных конструкциях"))
            {
                t.Start();
                if (!symbol.IsActive) symbol.Activate();

                List<NotchData> existingNotches = GetExistingNotches(doc, view, symbol);

                var visibleFloors = new FilteredElementCollector(doc, view.Id)
                    .OfClass(typeof(Floor))
                    .WhereElementIsNotElementType()
                    .Cast<Floor>()
                    .Where(f =>
                    {
                        if (f.SlabShapeEditor != null && f.SlabShapeEditor.IsEnabled) return false;
                        Parameter structParam = f.get_Parameter(BuiltInParameter.FLOOR_PARAM_IS_STRUCTURAL);
                        return structParam != null && structParam.AsInteger() == 1;
                    }).ToList();

                var verticalStructures = new FilteredElementCollector(doc, view.Id)
                    .WhereElementIsNotElementType()
                    .WherePasses(new LogicalOrFilter(
                        new ElementCategoryFilter(BuiltInCategory.OST_Walls),
                        new ElementCategoryFilter(BuiltInCategory.OST_Columns)))
                    .ToElements()
                    .Where(e => !(e is Wall w) || w.StructuralUsage != Autodesk.Revit.DB.Structure.StructuralWallUsage.NonBearing)
                    .ToList();

                Solid cutter = CreateSectionCutterSolid(view);
                Options opt = new Options { DetailLevel = ViewDetailLevel.Coarse };

                List<Tuple<double, double, double, double>> cutFloorsData = new List<Tuple<double, double, double, double>>();
                foreach (var floor in visibleFloors)
                {
                    Solid floorSolid = floor.GetLargestSolid(opt);
                    if (floorSolid != null)
                    {
                        try
                        {
                            Solid cutResult = BooleanOperationsUtils.ExecuteBooleanOperation(floorSolid, cutter, BooleanOperationsType.Intersect);
                            if (cutResult != null && cutResult.Volume > 0)
                            {
                                IList<Solid> floorLumps = SolidUtils.SplitVolumes(cutResult);
                                foreach (Solid fLump in floorLumps)
                                {
                                    double fMinX = double.MaxValue, fMaxX = double.MinValue;
                                    double fMinY = double.MaxValue, fMaxY = double.MinValue;
                                    foreach (Face face in fLump.Faces)
                                    {
                                        Mesh mesh = face.Triangulate();
                                        if (mesh != null)
                                        {
                                            foreach (XYZ vertex in mesh.Vertices)
                                            {
                                                XYZ loc = GeometryUtils.ToLocal(vertex, view);
                                                if (loc.X < fMinX) fMinX = loc.X;
                                                if (loc.X > fMaxX) fMaxX = loc.X;
                                                if (loc.Y < fMinY) fMinY = loc.Y;
                                                if (loc.Y > fMaxY) fMaxY = loc.Y;
                                            }
                                        }
                                    }
                                    cutFloorsData.Add(new Tuple<double, double, double, double>(fMinX, fMaxX, fMinY, fMaxY));
                                }
                            }
                        }
                        catch (Autodesk.Revit.Exceptions.InvalidOperationException) { }
                    }
                }

                foreach (Element elem in verticalStructures)
                {
                    if (elem is Wall w)
                    {
                        if (w.IsStackedWall) continue;
                        if (w.CrossSection != WallCrossSection.Vertical) continue;
                        if (w.WallType.Kind == WallKind.Curtain) continue;
                    }
                    else if (elem is FamilyInstance fi)
                    {
                        Parameter slantParam = fi.get_Parameter(BuiltInParameter.SLANTED_COLUMN_TYPE_PARAM);
                        if (slantParam != null && slantParam.AsInteger() != 0) continue;
                    }

                    double axisX = 0;
                    LocationCurve locCurve = elem.Location as LocationCurve;
                    LocationPoint locPoint = elem.Location as LocationPoint;

                    if (locCurve != null)
                    {
                        XYZ start = GeometryUtils.ToLocal(locCurve.Curve.GetEndPoint(0), view);
                        XYZ end = GeometryUtils.ToLocal(locCurve.Curve.GetEndPoint(1), view);
                        double dz = end.Z - start.Z;

                        if (Math.Abs(dz) < MIN_SEGMENT_LENGTH) continue;

                        double tParam = -start.Z / dz;

                        if (tParam < -JOIN_PARAM_OFFSET || tParam > 1.0 + JOIN_PARAM_OFFSET) continue;

                        axisX = start.X + (end.X - start.X) * tParam;
                    }
                    else if (locPoint != null)
                    {
                        axisX = GeometryUtils.ToLocal(locPoint.Point, view).X;
                    }

                    Solid elemSolid = elem.GetLargestSolid(opt);
                    if (elemSolid == null) continue;

                    try
                    {
                        Solid cutResult = BooleanOperationsUtils.ExecuteBooleanOperation(elemSolid, cutter, BooleanOperationsType.Intersect);
                        if (cutResult == null || cutResult.Volume <= 0) continue;

                        IList<Solid> lumps = SolidUtils.SplitVolumes(cutResult);
                        foreach (Solid lump in lumps)
                        {
                            double lMinY = double.MaxValue, lMaxY = double.MinValue;
                            foreach (Face face in lump.Faces)
                            {
                                Mesh mesh = face.Triangulate();
                                if (mesh != null)
                                {
                                    foreach (XYZ vertex in mesh.Vertices)
                                    {
                                        XYZ loc = GeometryUtils.ToLocal(vertex, view);
                                        if (loc.Y < lMinY) lMinY = loc.Y;
                                        if (loc.Y > lMaxY) lMaxY = loc.Y;
                                    }
                                }
                            }

                            if (lMinY >= lMaxY) continue;

                            List<Tuple<double, double>> occupiedY = new List<Tuple<double, double>>();
                            foreach (var fData in cutFloorsData)
                            {
                                double fMinX = fData.Item1;
                                double fMaxX = fData.Item2;
                                double fMinY = fData.Item3;
                                double fMaxY = fData.Item4;

                                if (axisX > fMinX - JOIN_PARAM_OFFSET && axisX < fMaxX + JOIN_PARAM_OFFSET)
                                {
                                    occupiedY.Add(new Tuple<double, double>(fMinY, fMaxY));
                                }
                            }

                            var sortedOcc = occupiedY.OrderBy(o => o.Item1).ToList();
                            List<Tuple<double, double>> segments = new List<Tuple<double, double>>();
                            double currentY = lMinY;

                            foreach (var occ in sortedOcc)
                            {
                                if (occ.Item1 >= lMaxY) break;

                                double segmentEnd = Math.Min(occ.Item1, lMaxY);
                                if (segmentEnd > currentY + 0.1)
                                {
                                    segments.Add(new Tuple<double, double>(currentY, segmentEnd));
                                }
                                currentY = Math.Max(currentY, occ.Item2);
                            }
                            if (currentY < lMaxY - 0.1) segments.Add(new Tuple<double, double>(currentY, lMaxY));

                            foreach (var seg in segments)
                            {
                                if (Math.Abs(seg.Item2 - seg.Item1) < minSegmentLength) continue;

                                double midY = (seg.Item1 + seg.Item2) / 2.0;
                                XYZ localPoint = new XYZ(axisX, midY, 0);
                                XYZ globalPoint = GeometryUtils.FromLocal(localPoint, view);
                                rawNotches.Add(new NotchData { Point = globalPoint, Angle = 0 });
                            }
                        }
                    }
                    catch (Autodesk.Revit.Exceptions.InvalidOperationException) { }
                }

                foreach (var data in MergePoints(view, rawNotches, mergeTolerance))
                {
                    TryPlaceNotch(doc, view, symbol, data.Point, data.Angle, existingNotches, mergeTolerance, stats);
                }
                t.Commit();
            }
            return stats;
        }

        public static NotchStats PlaceOnHorizontalStructures(Document doc, View view, FamilySymbol symbol, double minSegmentLength, double mergeTolerance)
        {
            NotchStats stats = new NotchStats();
            List<NotchData> rawNotches = new List<NotchData>();

            using (Transaction t = new Transaction(doc, "Размещение на горизонтальных конструкциях"))
            {
                t.Start();
                if (!symbol.IsActive) symbol.Activate();

                List<NotchData> existingNotches = GetExistingNotches(doc, view, symbol);

                var visibleFloors = new FilteredElementCollector(doc, view.Id)
                    .OfClass(typeof(Floor))
                    .WhereElementIsNotElementType()
                    .Cast<Floor>()
                    .Where(f =>
                    {
                        if (f.SlabShapeEditor != null && f.SlabShapeEditor.IsEnabled) return false;
                        Parameter structParam = f.get_Parameter(BuiltInParameter.FLOOR_PARAM_IS_STRUCTURAL);
                        return structParam != null && structParam.AsInteger() == 1;
                    }).ToList();

                var verticalStructures = new FilteredElementCollector(doc, view.Id)
                    .WhereElementIsNotElementType()
                    .WherePasses(new LogicalOrFilter(
                        new ElementCategoryFilter(BuiltInCategory.OST_Walls),
                        new ElementCategoryFilter(BuiltInCategory.OST_Columns)))
                    .ToElements()
                    .Where(e => !(e is Wall w) || w.StructuralUsage != Autodesk.Revit.DB.Structure.StructuralWallUsage.NonBearing)
                    .ToList();

                Solid cutter = CreateSectionCutterSolid(view);
                Options opt = new Options { DetailLevel = ViewDetailLevel.Coarse };

                List<Tuple<double, double, double, double>> cutWallsData = new List<Tuple<double, double, double, double>>();
                foreach (Element elem in verticalStructures)
                {
                    Solid elemSolid = elem.GetLargestSolid(opt);
                    if (elemSolid != null)
                    {
                        try
                        {
                            Solid cutResult = BooleanOperationsUtils.ExecuteBooleanOperation(elemSolid, cutter, BooleanOperationsType.Intersect);
                            if (cutResult != null && cutResult.Volume > 0)
                            {
                                double wMinX = double.MaxValue, wMaxX = double.MinValue;
                                double wMinY = double.MaxValue, wMaxY = double.MinValue;

                                foreach (Face face in cutResult.Faces)
                                {
                                    Mesh mesh = face.Triangulate();
                                    if (mesh != null)
                                    {
                                        foreach (XYZ vertex in mesh.Vertices)
                                        {
                                            XYZ loc = GeometryUtils.ToLocal(vertex, view);
                                            if (loc.X < wMinX) wMinX = loc.X;
                                            if (loc.X > wMaxX) wMaxX = loc.X;
                                            if (loc.Y < wMinY) wMinY = loc.Y;
                                            if (loc.Y > wMaxY) wMaxY = loc.Y;
                                        }
                                    }
                                }
                                double axisX = (wMinX + wMaxX) / 2.0;
                                double halfThickness = (wMaxX - wMinX) / 2.0;
                                cutWallsData.Add(new Tuple<double, double, double, double>(axisX, wMinY, wMaxY, halfThickness));
                            }
                        }
                        catch (Autodesk.Revit.Exceptions.InvalidOperationException) { }
                    }
                }

                foreach (Floor floor in visibleFloors)
                {
                    Solid floorSolid = floor.GetLargestSolid(opt);
                    if (floorSolid == null) continue;

                    try
                    {
                        Solid cutResult = BooleanOperationsUtils.ExecuteBooleanOperation(floorSolid, cutter, BooleanOperationsType.Intersect);
                        if (cutResult == null || cutResult.Volume <= 0) continue;

                        IList<Solid> lumps = SolidUtils.SplitVolumes(cutResult);
                        foreach (Solid lump in lumps)
                        {
                            double fMinX = double.MaxValue, fMaxX = double.MinValue;
                            double fMinY = double.MaxValue, fMaxY = double.MinValue;

                            foreach (Face face in lump.Faces)
                            {
                                Mesh mesh = face.Triangulate();
                                if (mesh != null)
                                {
                                    foreach (XYZ vertex in mesh.Vertices)
                                    {
                                        XYZ loc = GeometryUtils.ToLocal(vertex, view);
                                        if (loc.X < fMinX) fMinX = loc.X;
                                        if (loc.X > fMaxX) fMaxX = loc.X;
                                        if (loc.Y < fMinY) fMinY = loc.Y;
                                        if (loc.Y > fMaxY) fMaxY = loc.Y;
                                    }
                                }
                            }

                            if (fMinX > fMaxX) continue;
                            double midY = (fMinY + fMaxY) / 2.0;

                            List<double> splitPoints = new List<double> { fMinX };
                            foreach (var wData in cutWallsData)
                            {
                                double wAxisX = wData.Item1;
                                double wMinY = wData.Item2;
                                double wMaxY = wData.Item3;

                                if (wAxisX > fMinX + JOIN_PARAM_OFFSET && wAxisX < fMaxX - JOIN_PARAM_OFFSET)
                                {
                                    if (midY >= wMinY - 1.0 && midY <= wMaxY + 1.0)
                                    {
                                        splitPoints.Add(wAxisX);
                                    }
                                }
                            }

                            splitPoints.Add(fMaxX);
                            splitPoints = splitPoints.Distinct().OrderBy(p => p).ToList();

                            for (int i = 0; i < splitPoints.Count - 1; i++)
                            {
                                double po1 = splitPoints[i];
                                double po2 = splitPoints[i + 1];

                                if (Math.Abs(po2 - po1) < minSegmentLength) continue;

                                bool isStartEdge = Math.Abs(po1 - fMinX) < MIN_SEGMENT_LENGTH;
                                bool isEndEdge = Math.Abs(po2 - fMaxX) < MIN_SEGMENT_LENGTH;

                                if (isStartEdge || isEndEdge)
                                {
                                    double wallAxisX = isStartEdge ? po2 : po1;
                                    var edgeWall = cutWallsData.FirstOrDefault(w => Math.Abs(w.Item1 - wallAxisX) < MIN_SEGMENT_LENGTH);

                                    if (edgeWall != null)
                                    {
                                        double halfThickness = edgeWall.Item4;
                                        if (Math.Abs(po2 - po1) <= halfThickness + JOIN_PARAM_OFFSET) continue;
                                    }
                                }

                                double midX = (po1 + po2) / 2.0;
                                XYZ localPoint = new XYZ(midX, midY, 0);
                                XYZ globalPoint = GeometryUtils.FromLocal(localPoint, view);
                                rawNotches.Add(new NotchData { Point = globalPoint, Angle = Math.PI / 2 });
                            }
                        }
                    }
                    catch (Autodesk.Revit.Exceptions.InvalidOperationException) { }
                }

                foreach (var data in MergePoints(view, rawNotches, mergeTolerance))
                {
                    TryPlaceNotch(doc, view, symbol, data.Point, data.Angle, existingNotches, mergeTolerance, stats);
                }
                t.Commit();
            }
            return stats;
        }

        private static List<NotchData> MergePoints(View view, List<NotchData> source, double mergeTolerance)
        {
            List<NotchData> merged = new List<NotchData>();
            XYZ viewOrigin = view.Origin;
            XYZ rightDir = view.RightDirection;
            XYZ upDir = view.UpDirection;

            foreach (var current in source)
            {
                XYZ v1 = current.Point - viewOrigin;
                UV current2D = new UV(v1.DotProduct(rightDir), v1.DotProduct(upDir));

                bool isDuplicate = false;
                foreach (var m in merged)
                {
                    XYZ v2 = m.Point - viewOrigin;
                    UV m2D = new UV(v2.DotProduct(rightDir), v2.DotProduct(upDir));

                    if (current2D.DistanceTo(m2D) < mergeTolerance)
                    {
                        isDuplicate = true;
                        break;
                    }
                }

                if (!isDuplicate)
                {
                    merged.Add(current);
                }
            }
            return merged;
        }

        private static List<NotchData> FilterPoints(Document doc, View view, List<NotchData> rawNotches)
        {
            Phase viewPhase = null;
            Parameter phaseParam = view.get_Parameter(BuiltInParameter.VIEW_PHASE);
            if (phaseParam != null)
            {
                viewPhase = doc.GetElement(phaseParam.AsElementId()) as Phase;
            }

            double cutPlaneZ = 0;
            bool isPlan = view is ViewPlan;
            if (isPlan)
            {
                PlanViewRange viewRange = (view as ViewPlan).GetViewRange();
                double cutPlaneOffset = viewRange.GetOffset(PlanViewPlane.CutPlane);
                Level genLevel = doc.GetElement(view.GenLevel.Id) as Level;
                cutPlaneZ = genLevel.Elevation + cutPlaneOffset;
            }

            foreach (var notch in rawNotches)
            {
                XYZ localPoint = GeometryUtils.ToLocal(notch.Point, view);

                XYZ offsetDirLocal = new XYZ(Math.Cos(notch.Angle), Math.Sin(notch.Angle), 0);
                XYZ testP1 = GeometryUtils.FromLocal(localPoint + offsetDirLocal * MAX_PROJ_DISTANCE, view);
                XYZ testP2 = GeometryUtils.FromLocal(localPoint - offsetDirLocal * MAX_PROJ_DISTANCE, view);

                if (isPlan)
                {
                    testP1 = new XYZ(testP1.X, testP1.Y, cutPlaneZ);
                    testP2 = new XYZ(testP2.X, testP2.Y, cutPlaneZ);
                }

                Room room1 = doc.GetRoomAtPoint(testP1, viewPhase);
                Room room2 = doc.GetRoomAtPoint(testP2, viewPhase);

                List<ElementId> roomIds = new List<ElementId>();
                if (room1 != null) roomIds.Add(room1.Id);
                if (room2 != null) roomIds.Add(room2.Id);
                roomIds = roomIds.OrderBy(id => id.IntegerValue).ToList();

                notch.Room1Id = roomIds.Count > 0 ? roomIds[0] : ElementId.InvalidElementId;
                notch.Room2Id = roomIds.Count > 1 ? roomIds[1] : ElementId.InvalidElementId;
            }

            List<NotchData> filteredPoints = new List<NotchData>();

            var internalNotches = rawNotches.Where(n => n.Room1Id != ElementId.InvalidElementId && n.Room2Id != ElementId.InvalidElementId);
            var groupedInternal = internalNotches.GroupBy(n => new { RoomA = n.Room1Id, RoomB = n.Room2Id });

            foreach (var group in groupedInternal)
            {
                filteredPoints.Add(group.OrderByDescending(n => n.SegmentLength).First());
            }

            var externalNotches = rawNotches.Where(n =>
                (n.Room1Id != ElementId.InvalidElementId && n.Room2Id == ElementId.InvalidElementId) ||
                (n.Room1Id == ElementId.InvalidElementId && n.Room2Id != ElementId.InvalidElementId)
            );

            var groupedExternal = externalNotches.GroupBy(n => new
            {
                HostWall = n.HostID,
                ValidRoom = n.Room1Id != ElementId.InvalidElementId ? n.Room1Id : n.Room2Id
            });

            foreach (var group in groupedExternal)
            {
                filteredPoints.Add(group.OrderByDescending(n => n.SegmentLength).First());
            }

            var noRoomNotches = rawNotches.Where(n => n.Room1Id == ElementId.InvalidElementId && n.Room2Id == ElementId.InvalidElementId);
            filteredPoints.AddRange(noRoomNotches);

            return filteredPoints;
        }

        private static void RotateNotch(Document doc, View view, FamilyInstance notch, XYZ insertionPoint, double angle)
        {
            if (angle == 0) return;

            XYZ zAxis = view.RightDirection.CrossProduct(view.UpDirection);
            Line axis = Line.CreateUnbound(insertionPoint, zAxis);

            ElementTransformUtils.RotateElement(doc, notch.Id, axis, angle);
        }
    }

    public class NotchData
    {
        public XYZ Point { get; set; }
        public double Angle { get; set; }
        public ElementId HostID { get; set; }
        public double SegmentLength { get; set; }
        public ElementId Room1Id { get; set; } = ElementId.InvalidElementId;
        public ElementId Room2Id { get; set; } = ElementId.InvalidElementId;
    }
}
