using Autodesk.Revit.DB;
using System;

namespace PaksPlugin
{
    public static class GeometryUtils
    {
        /// <summary>
        /// Перевод точки из глобальных координат в локальные координаты вида (LCS)
        /// </summary>
        public static XYZ ToLocal(XYZ point, View view)
        {
            Transform t = Transform.Identity;
            t.BasisX = view.RightDirection;
            t.BasisY = view.UpDirection;
            t.BasisZ = view.ViewDirection;
            t.Origin = view.Origin;
            return t.Inverse.OfPoint(point);
        }

        /// <summary>
        /// Перевод точки из локальных координат вида в глобальные координаты Revit
        /// </summary>
        public static XYZ FromLocal(XYZ point, View view)
        {
            Transform t = Transform.Identity;
            t.BasisX = view.RightDirection;
            t.BasisY = view.UpDirection;
            t.BasisZ = view.ViewDirection;
            t.Origin = view.Origin;
            return t.OfPoint(point);
        }

        /// <summary>
        /// Извлечение чистой физической геометрии элемента с объемом больше нуля
        /// </summary>
        public static Solid GetLargestSolid(this Element elem, Options opt)
        {
            GeometryElement geomElem = elem.get_Geometry(opt);
            if (geomElem == null) return null;

            foreach (GeometryObject go in geomElem)
            {
                if (go is Solid s && s.Volume > 0) return s;

                if (go is GeometryInstance gi)
                {
                    foreach (GeometryObject instGo in gi.GetInstanceGeometry())
                    {
                        if (instGo is Solid instS && instS.Volume > 0) return instS;
                    }
                }
            }
            return null;
        }
    }
}


