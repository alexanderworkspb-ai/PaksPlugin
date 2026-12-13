using System.Collections.Generic;

namespace PaksPlugin
{
    public interface IParameterProvider
    {
        // Получение параметров для левого выпадающего списка (откуда берем)
        List<string> GetSourceParameters();

        // Получение параметров для правого выпадающего списка (куда пишем)
        List<string> GetTargetParameters();
    }
}

