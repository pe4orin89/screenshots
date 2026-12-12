using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using static Screenshots.Mac.Dialogs;

namespace Screenshots.Mac;

public sealed partial class MainWindow
{
    private Task Help()
    {
        var window = Dialogs.Window(this, "Help", 680, 620);

        static TextBlock Paragraph(string english, string[] translations, params string[] labels) => new()
        {
            Text = string.Format(Words.Localize(english, translations), labels.Select(label => (object)Words.T(label)).ToArray()),
            TextWrapping = TextWrapping.Wrap, LineHeight = 19
        };

        static StackPanel Section(string title, params Control[] contents)
        {
            var section = new StackPanel { Spacing = 6 };
            section.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = EditorStyles.Current["Accent"] });
            foreach (var content in contents) section.Children.Add(content);
            return section;
        }

        Grid Shortcut(string action, string keys)
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
            row.Children.Add(new TextBlock { Text = Words.T(action), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
            var keycap = new Border
            {
                Background = Palette["Input"], CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 3),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = keys, FontSize = 12, FontWeight = FontWeight.Medium }
            };
            Grid.SetColumn(keycap, 1);
            row.Children.Add(keycap);
            return row;
        }

        var basics = new StackPanel { Spacing = 14 };
        basics.Children.Add(Section(Words.T("Capture settings"), Paragraph(
            "Use the arrow next to “{0}” to choose an area, a window, the main display or a delay. “{1}” captures the last selected area again. Esc cancels capture.",
            ["Стрелка рядом с кнопкой «{0}» открывает выбор области, окна, основного экрана и задержки. Команда «{1}» снимает ту же область ещё раз. Esc отменяет захват.",
             "Usa la flecha junto a «{0}» para elegir un área, una ventana, la pantalla principal o un retraso. «{1}» vuelve a capturar el área elegida. Esc cancela la captura.",
             "La flèche à côté de « {0} » permet de choisir une zone, une fenêtre, l’écran principal ou un délai. « {1} » reprend la dernière zone sélectionnée. Échap annule la capture.",
             "Über den Pfeil neben „{0}“ wählst du einen Bereich, ein Fenster, den Hauptbildschirm oder eine Verzögerung. „{1}“ erfasst denselben Bereich erneut. Esc bricht die Aufnahme ab."],
            "Capture", "Repeat last area")));
        basics.Children.Add(Section(Words.T("Image"), Paragraph(
            "In the “{0}” menu on the tool island, “{1}” joins images, “{2}” changes the canvas edges, and “{3}” scales the screenshot layer. Hold Shift while dragging a resize handle to keep proportions.",
            ["В меню «{0}» на островке «{1}» объединяет файлы, «{2}» меняет границы холста, а «{3}» масштабирует слой снимка. Удерживайте Shift при перетаскивании точки, чтобы сохранить пропорции.",
             "En el menú «{0}» de la barra flotante, «{1}» une imágenes, «{2}» ajusta los bordes del lienzo y «{3}» escala la capa de la captura. Mantén Mayús al arrastrar un tirador para conservar las proporciones.",
             "Dans le menu « {0} » de la barre flottante, « {1} » assemble les images, « {2} » ajuste les bords du canevas et « {3} » redimensionne le calque de la capture. Maintenez Maj en faisant glisser une poignée pour garder les proportions.",
             "Im Menü „{0}“ der schwebenden Werkzeugleiste verbindet „{1}“ mehrere Bilder. „{2}“ ändert die Leinwandgrenzen. „{3}“ skaliert die Screenshot-Ebene. Halte beim Ziehen eines Griffs die Umschalttaste gedrückt, um die Proportionen zu erhalten."],
            "Image", "Stitch images", "Resize canvas", "Transform screenshot"), Paragraph(
            "Save as .shot to keep layers editable. Choose PNG or JPEG to export the image.",
            ["Сохраняйте в .shot для редактирования слоёв. Для экспорта изображения выберите PNG или JPEG.",
             "Guarda en .shot para conservar las capas editables. Elige PNG o JPEG para exportar la imagen.",
             "Enregistrez au format .shot pour garder les calques modifiables. Choisissez PNG ou JPEG pour exporter l’image.",
             "Speichere als .shot, damit die Ebenen bearbeitbar bleiben. Wähle PNG oder JPEG, um das Bild zu exportieren."])));
        basics.Children.Add(Section(Words.T("Text"), Paragraph(
            "Double-click text or a process block to edit it on the canvas. Enter adds a line, ⌘Enter applies and Esc cancels. Enable “{0}” under “{1}” to fit a label as its block changes size. Drag from a connection dot to another block to link them.",
            ["Дважды щёлкните текст или блок процесса, чтобы редактировать его на холсте. Enter добавляет строку, ⌘Enter применяет правку, Esc отменяет. Включите «{0}» в разделе «{1}», чтобы шрифт подстраивался под блок. Протяните связь от точки на одном блоке к другому.",
             "Haz doble clic en un texto o bloque de proceso para editarlo en el lienzo. Intro añade una línea, ⌘Intro aplica y Esc cancela. Activa «{0}» en «{1}» para ajustar el texto al tamaño del bloque. Arrastra un punto de conexión a otro bloque para enlazarlos.",
             "Double-cliquez sur un texte ou un bloc de processus pour le modifier sur le canevas. Entrée ajoute une ligne, ⌘Entrée valide et Échap annule. Activez « {0} » dans « {1} » pour adapter la taille du texte au bloc. Faites glisser un point de connexion vers un autre bloc pour les relier.",
             "Doppelklicke auf Text oder einen Prozessblock, um ihn auf der Leinwand zu bearbeiten. Eingabe fügt eine Zeile hinzu, ⌘Eingabe übernimmt und Esc bricht ab. Aktiviere „{0}“ in „{1}“, um die Schriftgröße an den Block anzupassen. Ziehe von einem Verbindungspunkt zum anderen Block, um sie zu verbinden."],
            "Auto-fit text", "Text options")));
        basics.Children.Add(Section(Words.T("Recognition"), Paragraph(
            "In “{0}”, use “{1}” to copy recognised text. Use “{2}” to edit it with a similar font and adjust its softness. OCR works offline in English, Russian, Spanish, French and German.",
            ["В меню «{0}» команда «{1}» позволяет скопировать распознанное. Команда «{2}» подбирает похожий шрифт и даёт отредактировать текст и настроить его мягкость. OCR работает без интернета для русского, английского, испанского, французского и немецкого.",
             "En «{0}», usa «{1}» para copiar el texto reconocido. «{2}» permite editarlo con una tipografía similar y ajustar su suavidad. El OCR funciona sin conexión en español, inglés, ruso, francés y alemán.",
             "Dans « {0} », utilisez « {1} » pour copier le texte reconnu. « {2} » permet de le modifier avec une police similaire et d’ajuster sa douceur. L’OCR fonctionne hors ligne en français, en anglais, en russe, en espagnol et en allemand.",
             "Unter „{0}“ kannst du mit „{1}“ erkannten Text kopieren. Mit „{2}“ bearbeitest du ihn mit einer ähnlichen Schrift und passt die Weichheit an. Die Texterkennung funktioniert offline für Deutsch, Englisch, Russisch, Spanisch und Französisch."],
            "Image", "Recognise text", "Replace text")));
        basics.Children.Add(Section(Words.T("Screenshot history"), Paragraph(
            "When history is enabled, images are added as soon as they enter the editor. Open “{0}” from the top bar’s … menu to reopen snapshots, remove individual entries or clear the archive.",
            ["Когда история включена, изображения попадают в неё сразу при добавлении в редактор. Откройте «{0}» через … в верхней панели, чтобы вернуть снимок, удалить отдельные записи или очистить архив.",
             "Si el historial está activo, las imágenes se guardan al entrar en el editor. Abre «{0}» desde el menú … de la barra superior para reabrir capturas, eliminar entradas o vaciar el historial.",
             "Lorsque l’historique est activé, les images y sont ajoutées dès leur arrivée dans l’éditeur. Ouvrez « {0} » depuis le menu … de la barre supérieure pour rouvrir ou supprimer des captures, ou vider l’historique.",
             "Bei aktiviertem Verlauf werden Bilder sofort beim Hinzufügen zum Editor erfasst. Öffne „{0}“ über das Menü … in der oberen Leiste, um Aufnahmen erneut zu öffnen, zu löschen oder den Verlauf zu leeren."],
            "Screenshot history")));
        basics.Children.Add(Section(Words.T("Shadow"), Paragraph(
            "In “{0}” or “{1}”, enable “{2}” and drag the dot to position it. For the highlighter, open “{3}” → “{4}”.",
            ["В разделе «{0}» или «{1}» включите «{2}» и переместите точку на круге. Для маркера откройте «{3}» → «{4}».",
             "En «{0}» o «{1}», activa «{2}» y arrastra el punto para colocar la sombra. Para el resaltador, abre «{3}» → «{4}».",
             "Dans « {0} » ou « {1} », activez « {2} » et faites glisser le point pour la positionner. Pour le surligneur, ouvrez « {3} » → « {4} ».",
             "Aktiviere „{2}“ unter „{0}“ oder „{1}“ und ziehe den Punkt an die gewünschte Position. Für den Textmarker öffne „{3}“ → „{4}“."],
            "Shape", "Text options", "Shadow", "Colour", "Outline and shadow")));
        basics.Children.Add(Section($"{Words.T("Layers")} · {Words.T("Styles")}", Paragraph(
            "Use “{0}” to select, reorder or remove objects. “{1}” saves separate settings for each tool. The button to the right of the island opens a single tool setting directly or lists the available settings.",
            ["В разделе «{0}» можно выбирать объекты, менять их порядок и удалять их. Раздел «{1}» сохраняет настройки отдельно для каждого инструмента. Кнопка справа от островка открывает единственный параметр сразу, а при нескольких показывает список.",
             "Usa «{0}» para seleccionar, ordenar o eliminar objetos. «{1}» guarda ajustes separados para cada herramienta. El botón a la derecha de la barra flotante abre un ajuste único directamente o muestra la lista de ajustes.",
             "Utilisez « {0} » pour sélectionner, réordonner ou supprimer des objets. « {1} » conserve les réglages de chaque outil. Le bouton à droite de la barre flottante ouvre directement l’option unique ou affiche la liste des options.",
             "Unter „{0}“ kannst du Objekte auswählen, neu anordnen und entfernen. „{1}“ speichert die Einstellungen der Werkzeuge getrennt. Die Schaltfläche rechts neben der Werkzeugleiste öffnet eine einzelne Einstellung direkt oder zeigt die verfügbaren Optionen an."],
            "Layers", "Styles")));

        var captureKeys = new StackPanel { Spacing = 5 };
        for (int i = 0; i < CaptureShortcuts.Length; i++)
            captureKeys.Children.Add(Shortcut(CaptureShortcuts[i].Label, mainEditor.captureHotkeys[i].Text));
        var editorKeys = new UniformGrid { Columns = 2, ColumnSpacing = 20, RowSpacing = 5 };
        foreach (var (action, keys) in new[]
        {
            ("New canvas", "⌘N"), ("Open", "⌘O"), ("Paste", "⌘V"), ("Paste into new tab", "⌘⇧V"),
            ("Copy", "⌘C"), ("Save", "⌘S"), ("Undo", "⌘Z"), ("Redo", "⌘⇧Z"),
            ("Select all objects", "⌘A"), ("Duplicate", "⌘D"), ("Close tab", "⌘W"), ("Quit", "⌘Q")
        }) editorKeys.Children.Add(Shortcut(action, keys));

        var shortcuts = new StackPanel { Spacing = 14 };
        shortcuts.Children.Add(Section(Words.T("Capture settings"), captureKeys, Paragraph(
            "In “{0}” → “{1}”, select a shortcut field and press the new combination. This page also shows where the shortcut is available.",
            ["В разделе «{0}» → «{1}» выберите поле и нажмите новое сочетание. Там же указано, где оно работает.",
             "En «{0}» → «{1}», selecciona un campo y pulsa la nueva combinación. En esa página también se indica dónde funciona el atajo.",
             "Dans « {0} » → « {1} », sélectionnez un champ et pressez le nouveau raccourci. Cette page indique aussi où le raccourci est disponible.",
             "Wähle unter „{0}“ → „{1}“ ein Feld aus und drücke die neue Tastenkombination. Dort siehst du auch, wo das Kürzel verfügbar ist."],
            "Settings", "Capture settings")));
        shortcuts.Children.Add(Section(Words.T("Editor"), editorKeys, Paragraph(
            "Use ⌘ and scroll to zoom around the pointer. Closing the main window hides the editor. Use the menu-bar icon to reopen it or ⌘Q to quit.",
            ["Удерживайте ⌘ при прокрутке, чтобы менять масштаб относительно курсора. Крестик скрывает основное окно. Значок в строке меню возвращает редактор, а ⌘Q завершает приложение.",
             "Mantén ⌘ al desplazarte para ampliar alrededor del puntero. Cerrar la ventana principal oculta el editor. Usa el icono de la barra de menús para volver a abrirlo o ⌘Q para salir.",
             "Maintenez ⌘ pendant le défilement pour zoomer autour du pointeur. Fermer la fenêtre principale masque l’éditeur. Rouvrez-le depuis l’icône de la barre des menus ou quittez avec ⌘Q.",
             "Halte beim Scrollen ⌘ gedrückt, um am Mauszeiger zu zoomen. Wenn du das Hauptfenster schließt, wird der Editor ausgeblendet. Öffne ihn über das Menüleistensymbol oder beende die App mit ⌘Q."])));

        TabItem Page(string title, Control content) => new()
        {
            Header = Words.T(title), Content = new Border { Padding = new Thickness(0, 14, 0, 0), Child = content }
        };
        var pages = new TabControl { Items = { Page("General", basics), Page("Keyboard shortcuts", shortcuts) }, SelectedIndex = 0 };
        pages.Classes.Add("settings-tabs");
        var close = Button("Close", () => window.Close());
        close.IsCancel = true;
        SetContent(window, pages, Row(close));
        return window.ShowDialog(this);
    }
}
