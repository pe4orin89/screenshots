using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots;

public partial class MainWindow
{
    private System.Windows.Forms.ToolStripMenuItem? _themeTrayItem;
    private void InitializeAppearance() { ThemeService.Changed += UpdateAppearance; UpdateAppearance(); }
    private void UpdateAppearance()
    {
        RefreshTextStyles();
        ThemeButton.ToolTip = L.T("Тема: ") + ThemeService.CurrentName + L.T(" · нажмите, чтобы переключить");
        if (_themeTrayItem != null) _themeTrayItem.Text = L.T("Тема: ") + ThemeService.CurrentName;
        if (_tray?.ContextMenuStrip is ThemedTrayMenu menu) menu.ApplyTheme();
        if (_hotkeys != null)
        {
            bool working = _hotkeys.Statuses.TrueForAll(s => s.Registered || string.IsNullOrWhiteSpace(s.Gesture));
            HotkeyStatusText.SetResourceReference(TextBlock.ForegroundProperty, working ? "AccentBrush" : "WarningBrush");
        }
        RenderTabs(); SyncProperties(); Surface.InvalidateVisual();
        UpdateCaptureMenu();
    }
    private void ToggleTheme()
    {
        string next = ThemeService.NextId;
        try { App.Settings.Theme = next; App.Store.SaveSettings(App.Settings); ThemeService.Apply(next); }
        catch (Exception ex) { ReportError(ex); }
    }
    private void ThemeButtonClick(object sender, RoutedEventArgs e) => ToggleTheme();
    private void ArrowRoundnessChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_sync && Surface != null) { double value = e.NewValue; Surface.UpdateSelected(a => a.ArrowRoundness = value); }
    }
    private void TabsMouseWheel(object sender, MouseWheelEventArgs e)
    {
        TabsScroll.ScrollToHorizontalOffset(TabsScroll.HorizontalOffset - e.Delta); e.Handled = true;
    }
    private void UpdatePropertySections(Annotation annotation)
    {
        EditorTool context = Surface.Selected?.Tool ?? Surface.Tool;
        bool loaded = Surface.Image != null;
        Visibility Show(bool value) => loaded && value ? Visibility.Visible : Visibility.Collapsed;
        ColorCard.Visibility = Show(context is not (EditorTool.Select or EditorTool.Crop or EditorTool.Eyedropper or EditorTool.RemoveStrip or EditorTool.Pixelate or EditorTool.Blur or EditorTool.Image or EditorTool.RegionSelect));
        ThicknessOptions.Visibility = Show(context is EditorTool.Arrow or EditorTool.Line or EditorTool.Rectangle or EditorTool.Ellipse or EditorTool.Pen or EditorTool.Magnify or EditorTool.Spotlight or EditorTool.ProcessBlock or EditorTool.ProcessConnector);
        FillOptions.Visibility = Show(context is EditorTool.Rectangle or EditorTool.Ellipse or EditorTool.Text or EditorTool.ProcessBlock or EditorTool.Step);
        ColorInput.Caption = context == EditorTool.Step ? L.T("Цвет номера") : L.T("Цвет");
        FillInput.Caption = context == EditorTool.Step ? L.T("Цвет круга") : L.T("Фон / заливка");
        ConnectorColorOptions.Visibility = Show(context is EditorTool.ProcessBlock or EditorTool.ProcessConnector);
        ColorInput.Visibility = context == EditorTool.ProcessConnector ? Visibility.Collapsed : Visibility.Visible;
        ArrowOptions.Visibility = Show(context == EditorTool.Arrow);
        TextOptionsCard.Visibility = Show(context == EditorTool.Text); FontOptionsCard.Visibility = Show(context is EditorTool.Text or EditorTool.Step);
        MagnificationOptions.Visibility = Show(context == EditorTool.Magnify); ObjectsCard.Visibility = Show(Surface.Objects.Count > 0);
        MagnificationValue.Text = "×" + annotation.Magnification.ToString("0.0", CultureInfo.InvariantCulture);
        ObjectSummary.Text = context == EditorTool.Image ? L.T("Фрагмент изображения") : context == EditorTool.Select ? L.T("Выберите объект") : Array.Find(Tools, t => t.Tool == context).Label ?? L.T("Свойства");
        ToolGuidanceText.Text = !loaded ? L.T("Сделайте снимок или откройте изображение. Каждый снимок появится в отдельной вкладке.") : ToolDescription(context);
        if (Surface.SelectionCount > 1)
        {
            ColorCard.Visibility = ArrowOptions.Visibility = TextOptionsCard.Visibility = FontOptionsCard.Visibility = MagnificationOptions.Visibility = Visibility.Collapsed;
            ObjectSummary.Text = L.T("Выбрано: ") + Surface.SelectionCount;
            ToolGuidanceText.Text = L.T("Общая рамка перемещает, масштабирует и поворачивает все выделенные объекты. Shift сохраняет пропорции или задаёт угол с шагом 15°. Ctrl+C / Ctrl+V и Ctrl+D копируют весь набор.");
        }
        UpdateInspector();
    }
    internal static string ToolDescription(EditorTool context) => context switch
        {
            EditorTool.Line => L.T("Протяните мышью от начала линии к концу. После рисования линию можно выбрать и изменить."),
            EditorTool.Rectangle => L.T("Протяните мышью прямоугольник. Shift делает квадрат. Цвет, заливка и толщина меняются в верхней строке."),
            EditorTool.Ellipse => L.T("Протяните мышью эллипс. Shift делает круг. Цвет, заливка и толщина меняются в верхней строке."),
            EditorTool.Pen => L.T("Рисуйте свободную линию с зажатой левой кнопкой. Цвет и толщина настраиваются сверху."),
            EditorTool.Highlight => L.T("Протяните полупрозрачную цветную область поверх содержимого. Она выделяет детали, сохраняя их видимость."),
            EditorTool.Arrow => L.T("Потяните круглые точки, чтобы задать изгибы. Квадратные точки меняют начало и конец стрелки."),
            EditorTool.Text => L.T("Нажмите на холст и печатайте. Двойной щелчок — редактировать. Enter — новая строка, Ctrl+Enter — готово, Esc — отмена."),
            EditorTool.ProcessBlock => L.T("Нарисуйте блок и введите текст. Тяните круглый порт к другому блоку, чтобы связать их. Двойной щелчок — изменить текст."),
            EditorTool.ProcessConnector => L.T("Тяните круглую точку на конце связи к другому порту или блоку. Отпускание на пустом месте отменяет перенос. Ctrl+Z — отмена."),
            EditorTool.CanvasResize => L.T("Тяните маркеры на границах холста. Содержимое не растягивается; Ctrl+Z отменяет изменение."),
            EditorTool.Step => L.T("Нажмите в нужном месте. Следующий шаг получит следующий номер; размер круга меняется вместе с размером шрифта."),
            EditorTool.Magnify => L.T("Обведите область: внутри рамки появится увеличенный фрагмент. Кнопка «Форма» задаёт масштаб лупы."),
            EditorTool.Crop => L.T("Выделите прямоугольник, который нужно оставить. Действие можно отменить."),
            EditorTool.Pixelate => L.T("Обведите участок. Кнопка «Сила» задаёт размер блока пикселизации от 2 до 200 px."),
            EditorTool.Blur => L.T("Обведите участок. Кнопка «Сила» задаёт радиус размытия от 1 до 100 px."),
            EditorTool.Eyedropper => L.T("Нажмите на цвет в снимке: он станет цветом для разметки."),
            EditorTool.RemoveStrip => L.T("Выделите лишнюю полосу. Части снимка соединятся; действие можно отменить."),
            EditorTool.Image => L.T("Восемь маркеров меняют размер. Круглый маркер над рамкой поворачивает объект. Shift сохраняет пропорции и задаёт поворот с шагом 15°."),
            EditorTool.RegionSelect => L.T("Обведите область, затем Ctrl+C и Ctrl+V. Копия станет отдельным объектом. Esc снимает выделение."),
            EditorTool.Select => L.T("Ctrl+щелчок добавляет или исключает объект. Рамка на свободном месте выделяет несколько объектов. Ctrl+A выбирает все. Пробел или средняя кнопка перемещает холст."),
            _ => L.T("Протяните мышью по снимку. После рисования объект можно выбрать, переместить и отредактировать.")
        };

}
