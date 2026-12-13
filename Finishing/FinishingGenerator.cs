using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;

namespace PaksPlugin
{
    public static class FinishingGenerator
    {
        public static GenerationReport Generate(Document doc, List<Room> rooms, FinishingSettings settings, FinishingCache cache)
        {
            GenerationReport report = new GenerationReport();

            foreach (Room room in rooms)
            {
                SpatialElementGeometryResults calcResults = null;
                Solid roomSolid = GetRoomSolid(doc, room, out calcResults, report.Errors);

                if (roomSolid == null) continue;

                if (settings.GenerateFloor)
                    report.FloorsCreated += CreateFloor(doc, room, roomSolid, settings, cache, report.Errors);

                if (settings.GenerateCeiling)
                    report.CeilingsCreated += CreateCeiling(doc, room, roomSolid, settings, cache, report.Errors);

                if (settings.GenerateWall)
                {
                    List<Wall> createdWalls = CreateWall(doc, room, roomSolid, calcResults, settings, cache, report.Errors);
                    report.WallsCreated += createdWalls.Count;

                    if (settings.JoinWalls && createdWalls.Count > 1)
                    {
                        JoinFinishingWalls(doc, createdWalls);
                    }
                }
            }

            return report;
        }

        private static Solid GetRoomSolid(Document doc, Room room, out SpatialElementGeometryResults calcResults, List<string> errors)
        {
            calcResults = null;
            Solid roomSolid = null;

            try
            {
                if (SpatialElementGeometryCalculator.CanCalculateGeometry(room))
                {
                    SpatialElementGeometryCalculator calc = new SpatialElementGeometryCalculator(doc);
                    calcResults = calc.CalculateSpatialElementGeometry(room);
                    roomSolid = calcResults.GetGeometry();
                }
            }
            catch (Exception ex)
            {
                // Логируем, но продолжаем пытаться получить геометрию резервным способом
                errors.Add($"Пом. {room.Number}: SpatialElementGeometryCalculator не смог вычислить геометрию ({ex.Message}). Использован резервный метод.");
            }

            if (roomSolid == null)
            {
                Options geomOptions = new Options { ComputeReferences = true };
                GeometryElement geomElement = room.get_Geometry(geomOptions);
                if (geomElement != null)
                {
                    foreach (GeometryObject geomObj in geomElement)
                    {
                        if (geomObj is Solid s && s.Faces.Size > 0)
                        {
                            roomSolid = s;
                            break;
                        }
                    }
                }
            }

            return roomSolid;
        }

        private static int CreateFloor(Document doc, Room room, Solid roomSolid, FinishingSettings settings, FinishingCache cache, List<string> errors)
        {
            int createdCount = 0;
            string typeName = room.LookupParameter(settings.FloorParam)?.AsString();
            if (string.IsNullOrWhiteSpace(typeName)) return 0;

            if (!cache.FloorTypes.TryGetValue(typeName, out FloorType floorType))
            {
                errors.Add($"Пом. {room.Number}: Тип пола '{typeName}' не найден.");
                return 0;
            }

            foreach (Face face in roomSolid.Faces)
            {
                if (face is PlanarFace planarFace && Math.Abs(planarFace.FaceNormal.Z - (-1)) < 1e-6)
                {
                    try
                    {
                        Floor newFloor = Floor.Create(doc, planarFace.GetEdgesAsCurveLoops(), floorType.Id, room.LevelId);
                        double offset = planarFace.Origin.Z - room.Level.Elevation;
                        newFloor.get_Parameter(BuiltInParameter.FLOOR_HEIGHTABOVELEVEL_PARAM).Set(offset);

                        SetParameterSafe(newFloor, settings.TargetParam, room.Number);
                        SetRoomBounding(newFloor, settings.FloorBounding);
                        createdCount++;
                    }
                    catch (Exception ex)
                    {
                        errors.Add($"Пом. {room.Number}: Ошибка пола - {ex.Message}");
                    }
                }
            }
            return createdCount;
        }

        private static int CreateCeiling(Document doc, Room room, Solid roomSolid, FinishingSettings settings, FinishingCache cache, List<string> errors)
        {
            int createdCount = 0;
            string typeName = room.LookupParameter(settings.CeilingParam)?.AsString();
            if (string.IsNullOrWhiteSpace(typeName)) return 0;

            if (!cache.CeilingTypes.TryGetValue(typeName, out CeilingType ceilingType))
            {
                errors.Add($"Пом. {room.Number}: Тип потолка '{typeName}' не найден.");
                return 0;
            }

            double ceilingThickness = ceilingType.GetCompoundStructure()?.GetWidth() ?? 0;

            foreach (Face face in roomSolid.Faces)
            {
                if (face is PlanarFace planarFace && Math.Abs(planarFace.FaceNormal.Z - 1) < 1e-6)
                {
                    try
                    {
                        Ceiling newCeiling = Ceiling.Create(doc, planarFace.GetEdgesAsCurveLoops(), ceilingType.Id, room.LevelId);
                        double offset = (planarFace.Origin.Z - room.Level.Elevation) - ceilingThickness;
                        newCeiling.get_Parameter(BuiltInParameter.CEILING_HEIGHTABOVELEVEL_PARAM).Set(offset);

                        SetParameterSafe(newCeiling, settings.TargetParam, room.Number);
                        SetRoomBounding(newCeiling, settings.CeilingBounding);
                        createdCount++;
                    }
                    catch (Exception ex)
                    {
                        errors.Add($"Пом. {room.Number}: Ошибка потолка - {ex.Message}");
                    }
                }
            }
            return createdCount;
        }

        private static List<Wall> CreateWall(Document doc, Room room, Solid roomSolid, SpatialElementGeometryResults calcResults, FinishingSettings settings, FinishingCache cache, List<string> errors)
        {
            List<Wall> createdWalls = new List<Wall>();
            string typeName = room.LookupParameter(settings.WallParam)?.AsString();
            if (string.IsNullOrWhiteSpace(typeName)) return createdWalls;

            if (!cache.WallTypes.TryGetValue(typeName, out WallType wallType))
            {
                errors.Add($"Пом. {room.Number}: Тип стены '{typeName}' не найден.");
                return createdWalls;
            }

            double wallThickness = wallType.Width;

            foreach (Face face in roomSolid.Faces)
            {
                if (!(face is PlanarFace planarFace)) continue;
                XYZ normal = planarFace.FaceNormal;

                if (Math.Abs(normal.Z) < 1e-6)
                {
                    try
                    {
                        IList<CurveLoop> curveLoops = planarFace.GetEdgesAsCurveLoops();
                        if (curveLoops.Count == 0) continue;
                        CurveLoop outerLoop = curveLoops.OrderByDescending(cl => cl.GetExactLength()).First();

                        XYZ offsetVector = normal.Negate().Normalize() * (wallThickness / 2.0);
                        Transform transform = Transform.CreateTranslation(offsetVector);

                        List<Curve> profile = new List<Curve>();
                        double minZ = double.MaxValue;
                        foreach (Curve curve in outerLoop)
                        {
                            Curve transformedCurve = curve.CreateTransformed(transform);
                            profile.Add(transformedCurve);
                            if (transformedCurve.GetEndPoint(0).Z < minZ) minZ = transformedCurve.GetEndPoint(0).Z;
                            if (transformedCurve.GetEndPoint(1).Z < minZ) minZ = transformedCurve.GetEndPoint(1).Z;
                        }

                        Wall newWall = Wall.Create(doc, profile, wallType.Id, room.LevelId, false, normal);
                        newWall.Flip();
                        newWall.get_Parameter(BuiltInParameter.WALL_KEY_REF_PARAM)?.Set((int)WallLocationLine.FinishFaceInterior);

                        double baseOffset = minZ - room.Level.Elevation;
                        newWall.get_Parameter(BuiltInParameter.WALL_BASE_OFFSET)?.Set(baseOffset);

                        SetParameterSafe(newWall, settings.TargetParam, room.Number);
                        SetRoomBounding(newWall, settings.WallBounding);

                        if (!settings.JoinWalls)
                        {
                            WallUtils.DisallowWallJoinAtEnd(newWall, 0);
                            WallUtils.DisallowWallJoinAtEnd(newWall, 1);
                        }

                        if (calcResults != null)
                        {
                            JoinWithHostWall(doc, newWall, calcResults, face);
                        }

                        createdWalls.Add(newWall);
                    }
                    catch (Exception ex)
                    {
                        errors.Add($"Пом. {room.Number}: Ошибка профильной стены - {ex.Message}");
                    }
                }
            }
            return createdWalls;
        }

        private static void JoinWithHostWall(Document doc, Wall newWall, SpatialElementGeometryResults calcResults, Face face)
        {
            IList<SpatialElementBoundarySubface> subfaces = calcResults.GetBoundaryFaceInfo(face);
            foreach (SpatialElementBoundarySubface subface in subfaces)
            {
                if (subface.SpatialBoundaryElement != null)
                {
                    Element hostElement = doc.GetElement(subface.SpatialBoundaryElement.HostElementId);
                    if (hostElement is Wall baseWall)
                    {
                        if (!JoinGeometryUtils.AreElementsJoined(doc, newWall, baseWall))
                        {
                            JoinGeometryUtils.JoinGeometry(doc, newWall, baseWall);
                            if (JoinGeometryUtils.IsCuttingElementInJoin(doc, newWall, baseWall))
                            {
                                JoinGeometryUtils.SwitchJoinOrder(doc, newWall, baseWall);
                            }
                        }
                    }
                }
            }
        }

        private static void JoinFinishingWalls(Document doc, List<Wall> createdWalls)
        {
            for (int i = 0; i < createdWalls.Count; i++)
            {
                for (int j = i + 1; j < createdWalls.Count; j++)
                {
                    try
                    {
                        if (!JoinGeometryUtils.AreElementsJoined(doc, createdWalls[i], createdWalls[j]))
                        {
                            JoinGeometryUtils.JoinGeometry(doc, createdWalls[i], createdWalls[j]);
                        }
                    }
                    catch { /* Допускаем пропуск сшивки, если элементы не пересекаются */ }
                }
            }
        }

        private static void SetRoomBounding(Element element, bool isBounding)
        {
            Parameter boundingParam = element.get_Parameter(BuiltInParameter.WALL_ATTR_ROOM_BOUNDING);
            if (boundingParam != null && !boundingParam.IsReadOnly)
            {
                boundingParam.Set(isBounding ? 1 : 0);
            }
        }

        private static void SetParameterSafe(Element element, string paramName, string value)
        {
            Parameter param = element.LookupParameter(paramName);
            if (param != null && !param.IsReadOnly)
            {
                param.Set(value);
            }
        }
    }
}
