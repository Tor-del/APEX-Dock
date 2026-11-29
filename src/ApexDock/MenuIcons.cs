using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Linq;

namespace ApexDock;

internal static class MenuIcons
{
    public static UIElement For(string label)
    {
        label = L.English.FirstOrDefault(pair => pair.Value == label).Key ?? label;
        string shape = label switch
        {
            "Показать и активировать" => "M3,13 L15,1 M5,1 H15 V11",
            "Восстановить" => "M5,5 V1 H17 V13 H13 M1,5 H13 V17 H1 Z",
            "Свернуть" => "M2,13 H16",
            "Развернуть" => "M2,2 H16 V16 H2 Z",
            "Закрыть окно" => "M3,3 L15,15 M15,3 L3,15",
            "Завершить процесс…" => "M6,1 H12 L17,6 V12 L12,17 H6 L1,12 V6 Z M6,6 L12,12 M12,6 L6,12",
            "Запустить ещё раз" => "M3,6 A7,7 0 1 1 3,13 M3,1 V6 H8",
            "Закрепить на панели" => "M6,1 H12 M7,1 V7 L4,11 H14 L11,7 V1 M9,11 V17",
            "Открепить ярлык" or "Открепить приложение" => "M6,1 H12 M7,1 V7 L4,11 H14 L11,7 V1 M9,11 V17 M2,2 L16,16",
            "Добавить ярлык…" => "M9,2 V16 M2,9 H16",
            "Вернуть на основной монитор" => "M1,1 H6 M1,1 V6 M17,1 H12 M17,1 V6 M1,17 H6 M1,17 V12 M17,17 H12 M17,17 V12",
            "Выход" => "M7,2 H2 V16 H7 M7,9 H17 M13,5 L17,9 L13,13",
            _ => "M1,5 H17 M1,13 H17 M6,2 V8 M12,10 V16"
        };
        var path = new Path { Data = Geometry.Parse(shape), Width = 16, Height = 16, Stretch = Stretch.Uniform,
            Stroke = label == "Завершить процесс…" ? new SolidColorBrush(Color.FromRgb(255, 143, 155)) : Appearance.Brush("MutedBrush"),
            StrokeThickness = 1.5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, SnapsToDevicePixels = true };
        if (label != "Завершить процесс…") path.SetResourceReference(Path.StrokeProperty, "MutedBrush");
        return path;
    }
}
