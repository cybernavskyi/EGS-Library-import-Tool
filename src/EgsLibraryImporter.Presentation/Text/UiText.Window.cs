using EgsLibraryImporter.Core.Scanning;

namespace EgsLibraryImporter.Presentation.Text;

/// <summary>
/// Window-level chrome texts: titles, navigation, language menu, labels, filters, buttons, tooltips and startup messages.
/// </summary>
public static partial class UiText
{
    // ---------------------------------------------------------------- Window and start-up

    public static string AppTitle => "EGS Library Importer";

    public static string VersionText(string version) => $"v{version}";

    /// <summary>The status line while nothing runs.</summary>
    public static string StatusReady => T("READY", "ГОТОВО", "ГОТОВО");

    /// <summary>Accessible name of the busy indicator in the status line.</summary>
    public static string BusyIndicatorName => T("Working", "Выполняется операция", "Виконується операція");

    public static string SectionsName => T("Sections", "Разделы", "Розділи");

    public static string GamesSectionTitle => T("Games", "Игры", "Ігри");

    public static string LanguageSwitcherName => T("Interface language", "Язык интерфейса", "Мова інтерфейсу");

    public static string LanguageSwitcherTip => T("Choose interface language.", "Выбрать язык интерфейса.", "Вибрати мову інтерфейсу.");

    public static string LanguageAutoOption => T("Auto (Windows)", "Авто (язык Windows)", "Авто (мова Windows)");

    public static string LanguageMenuButtonText(bool isAuto, AppLanguage current)
    {
        var code = AppLanguages.ShortCode(current);
        return isAuto
            ? T($"Auto ({code})", $"Авто ({code})", $"Авто ({code})")
            : code;
    }

    public static string DismissMessageName => T("Dismiss message", "Закрыть сообщение", "Закрити сповіщення");

    public static string SeverityLabel(NotificationSeverity severity) => severity switch
    {
        NotificationSeverity.Success => T("Success", "Успешно", "Успішно"),
        NotificationSeverity.Warning => T("Warning", "Предупреждение", "Попередження"),
        NotificationSeverity.Error => T("Error", "Ошибка", "Помилка"),
        _ => T("Info", "Информация", "Інформація"),
    };

    /// <summary>Lead-in of the test-mode line (followed by <see cref="TestModeText"/>).</summary>
    public static string TestModeTitle => T("TEST MODE:", "ТЕСТОВЫЙ РЕЖИМ:", "ТЕСТОВИЙ РЕЖИМ:");

    public static string TestModeText(string epicDataFolder, string dataFolder) => T(
        "Only test data is read and changed. The real Epic Games Launcher is neither checked nor closed: in this mode it always counts as closed. "
        + $"Epic data: {epicDataFolder}. Program data (settings and backups): {dataFolder}.",
        "Работа только с тестовыми данными. Реальный Epic Games Launcher не проверяется и не закрывается: в этом режиме он всегда считается закрытым. "
        + $"Данные Epic: {epicDataFolder}. Данные программы (настройки и бэкапы): {dataFolder}.",
        "Робота лише з тестовими даними. Справжній Epic Games Launcher не перевіряється і не закривається: у цьому режимі він завжди вважається закритим. "
        + $"Дані Epic: {epicDataFolder}. Дані програми (налаштування та бекапи): {dataFolder}.");

    public static string StartupErrorTitle => T(
        "Can't start with these arguments",
        "Не удалось запустить с этими параметрами",
        "Не вдалося запустити з цими параметрами");

    /// <summary>The start-up settings were not understood; nothing was read or changed.</summary>
    public static string StartupErrorText(string problem) =>
        problem + T(
            " Nothing was read or changed. Fix the startup arguments and launch again.",
            " Ничего не прочитано и не изменено. Исправьте параметры запуска и откройте программу снова.",
            " Нічого не прочитано й не змінено. Виправте параметри запуску та відкрийте програму знову.");

    public static string StartupFailedTitle => T("Couldn't start the program", "Не удалось запустить программу", "Не вдалося запустити програму");

    public static string StartupFailedText => T(
        "An unexpected error happened while starting. Nothing was changed. Restart the app or check technical details.",
        "При запуске произошла непредвиденная ошибка. Ничего не изменено. Перезапустите программу или откройте технические детали.",
        "Під час запуску сталася неочікувана помилка. Нічого не змінено. Перезапустіть програму або відкрийте технічні подробиці.");

    public static string ArgumentUnknown(string argument) => T(
        $"\"{argument}\" is not a recognized option. Supported options: --epic-data <folder>, --data-dir <folder>, --theme light or --theme dark, and --lang en|ru|uk.",
        $"Параметр \"{argument}\" не поддерживается. Доступны: --epic-data <папка>, --data-dir <папка>, --theme light / --theme dark и --lang en|ru|uk.",
        $"Параметр «{argument}» не підтримується. Доступні: --epic-data <тека>, --data-dir <тека>, --theme light / --theme dark та --lang en|ru|uk.");

    public static string ArgumentMissingValue(string option) => T(
        $"{option} must be followed by a folder.",
        $"После {option} нужно указать папку.",
        $"Після {option} потрібно вказати теку.");

    public static string ArgumentMissingTheme => T(
        "--theme must be followed by light or dark.",
        "После --theme укажите light или dark.",
        "Після --theme вкажіть light або dark.");

    public static string ArgumentThemeInvalid(string value) => T(
        $"\"{value}\" is not a valid theme. Use --theme light or --theme dark, or omit it to follow Windows.",
        $"\"{value}\" — неизвестная тема. Используйте --theme light или --theme dark, либо уберите флаг.",
        $"«{value}» — невідома тема. Використовуйте --theme light або --theme dark, або не вказуйте цей параметр, щоб використовувати тему Windows.");

    public static string ArgumentMissingLang => T(
        "--lang must be followed by en, ru or uk.",
        "После --lang укажите en, ru или uk.",
        "Після --lang вкажіть en, ru або uk.");

    public static string ArgumentLangInvalid(string value) => T(
        $"\"{value}\" is not a supported language. Use --lang en, --lang ru or --lang uk.",
        $"Язык \"{value}\" не поддерживается. Используйте --lang en, --lang ru или --lang uk.",
        $"Мова «{value}» не підтримується. Використовуйте --lang en, --lang ru або --lang uk.");

    public static string ArgumentRepeated(string option) => T(
        $"{option} was specified more than once.",
        $"Параметр {option} указан больше одного раза.",
        $"Параметр {option} вказано більше одного разу.");

    public static string ArgumentNotFullPath(string option, string value) => T(
        $"\"{value}\" for {option} must be a full path starting with a drive letter (e.g. D:\\Test).",
        $"Путь \"{value}\" для {option} должен быть полным и начинаться с буквы диска (например, D:\\Test).",
        $"Шлях «{value}» для {option} має бути повним і починатися з літери диска (наприклад, D:\\Test).");

    public static string ArgumentFolderMissing(string option, string value) => T(
        $"Folder {value} specified for {option} doesn't exist.",
        $"Папка {value}, указанная для {option}, не существует.",
        $"Тека {value}, вказана для {option}, не існує.");

    public static string ArgumentOverlapsRealDataFolder(string value, string realFolder) => T(
        $"--data-dir folder {value} overlaps the real program data folder {realFolder}. Choose a separate test folder.",
        $"Папка --data-dir ({value}) пересекается с реальной папкой данных программы ({realFolder}). Выберите отдельную тестовую папку.",
        $"Тека --data-dir ({value}) перетинається зі справжньою текою даних програми ({realFolder}). Виберіть окрему тестову теку.");

    public static string ArgumentOverlapsRealEpicData(string value, string realFolder) => T(
        $"--epic-data folder {value} overlaps the real Epic data folder {realFolder}. Choose a separate test folder.",
        $"Папка --epic-data ({value}) пересекается с реальной папкой данных Epic ({realFolder}). Выберите отдельную тестовую папку.",
        $"Тека --epic-data ({value}) перетинається зі справжньою текою даних Epic ({realFolder}). Виберіть окрему тестову теку.");

    public static string ArgumentsNotTogether => T(
        "--epic-data and --data-dir must be passed together so test data never mixes with real data.",
        "--epic-data и --data-dir нужно передавать вместе, чтобы тестовые данные не смешивались с реальными.",
        "--epic-data та --data-dir потрібно передавати разом, щоб тестові дані не змішувалися зі справжніми.");

    // ---------------------------------------------------------------- Closing the window

    public static string CloseBlockedTitle => T("Can't close right now", "Сейчас окно закрыть нельзя", "Зараз вікно закрити не можна");

    public static string CloseBlockedText => T(
        "Files or launcher entries are being written. Stopping halfway could leave things half-changed; wait a few seconds until this finishes.",
        "Идёт запись изменений. Подождите пару секунд до завершения, чтобы не оставить данные в неполном состоянии.",
        "Триває запис змін. Зачекайте кілька секунд до завершення, щоб не залишити дані в неповному стані.");

    // ---------------------------------------------------------------- Banners

    public static string CloseLauncherTip => T("Ask to close Epic Games Launcher so games can be imported.", "Закрыть Epic Games Launcher с подтверждением.", "Закрити Epic Games Launcher із підтвердженням.");

    public static string CheckLauncherAgainTip => T("Check again whether Epic Games Launcher is running.", "Проверить статус Epic Games Launcher ещё раз.", "Перевірити статус Epic Games Launcher ще раз.");

    public static string ConfirmCloseLauncherTip => T("Close Epic Games Launcher now.", "Закрыть Epic Games Launcher сейчас.", "Закрити Epic Games Launcher зараз.");

    public static string KeepLauncherOpenTip => T("Leave Epic Games Launcher running.", "Оставить Epic Games Launcher открытым.", "Залишити Epic Games Launcher відкритим.");

    public static string RecoverTip => T("Preview recovery steps before confirming.", "Показать план восстановления перед подтверждением.", "Показати план відновлення перед підтвердженням.");

    public static string DismissBackupTip => T("Inspect backup folder before moving to Recycle Bin.", "Проверить папку бэкапа перед отправкой в Корзину.", "Перевірити теку бекапу перед переміщенням до Кошика.");

    public static string InterruptedCheckFailedTitle => T("Unfinished imports weren't checked", "Незавершённые импорты не проверены", "Незавершені імпорти не перевірено");

    public static string InterruptedCheckFailedText => T(
        "Couldn't check the backups folder. Importing stays locked until this succeeds.",
        "Не удалось проверить папку бэкапов. Импорт заблокирован до успешной проверки.",
        "Не вдалося перевірити теку бекапів. Імпорт заблоковано до успішної перевірки.");

    public static string CheckInterruptedAgainButton => T("Check again", "Проверить снова", "Перевірити знову");

    public static string CheckInterruptedAgainTip => T("Check backups folder again.", "Проверить папку бэкапов ещё раз.", "Перевірити теку бекапів ще раз.");

    public static string ClearMessagesButton => T("Clear all", "Очистить все", "Очистити все");

    public static string ClearMessagesTip => T("Dismiss all notifications.", "Скрыть все уведомления.", "Приховати всі сповіщення.");

    public static string TechnicalDetailsHeader => T("Technical details", "Технические детали", "Технічні подробиці");

    // In operation panels each header names what its details belong to, keeping them distinct and consistent.

    public static string GameTechnicalDetailsHeader => T("Technical details: game", "Технические детали: игра", "Технічні подробиці: гра");

    public static string FolderTechnicalDetailsHeader => T("Technical details: folder", "Технические детали: папка", "Технічні подробиці: тека");

    public static string StepTechnicalDetailsHeader => T("Technical details: step", "Технические детали: шаг", "Технічні подробиці: крок");

    public static string OperationTechnicalDetailsHeader => T("Technical details: operation", "Технические детали: операция", "Технічні подробиці: операція");

    public static string TechnicalDetailsTip => T(
        "Show paths, IDs and raw error messages for troubleshooting.",
        "Показать пути, идентификаторы и тексты ошибок для диагностики.",
        "Показати шляхи, ідентифікатори та тексти помилок для діагностики.");

    // ---------------------------------------------------------------- Empty / Onboarding & Folders

    public static string EmptyFoldersKicker => T("STEP 1 OF 2 >>> FOLDERS", "ШАГ 1 ИЗ 2 >>> ПАПКИ", "КРОК 1 З 2 >>> ТЕКИ");

    public static string EmptyFoldersTitle => T(
        "Where are your Epic games stored?",
        "Где лежат ваши игры Epic?",
        "Де зберігаються ваші ігри Epic?");

    public static string EmptyFoldersDesc => T(
        "Pick a folder. The app scans it read-only and lists every game you can register back into Epic Games Launcher without re-downloading.",
        "Укажите папку с играми: программа просканирует её только на чтение и покажет, какие игры можно добавить в лаунчер без повторной загрузки.",
        "Вкажіть теку з іграми: програма лише прочитає її вміст, нічого не змінюючи, і покаже, які ігри можна додати до лаунчера без повторного завантаження.");

    public static string FoldersButtonLabel(int count) => _currentLanguage switch
    {
        AppLanguage.Ru => $"ПАПКИ ({FormatCount(count)})",
        AppLanguage.Uk => $"ТЕКИ ({FormatCount(count)})",
        _ => $"FOLDERS ({FormatCount(count)})",
    };

    public static string AddFolderButton => T("Choose folder…", "Выбрать папку…", "Вибрати теку…");

    public static string AddFolderTip => T("Pick a folder to scan.", "Выбрать папку для поиска игр.", "Вибрати теку для пошуку ігор.");

    public static string FolderPathPlaceholder => T("Or paste a path, e.g. D:\\Epic Games", "Или вставьте путь, например D:\\Epic Games", "Або вставте шлях, наприклад D:\\Epic Games");

    public static string FolderPathName => T("Folder path", "Путь к папке", "Шлях до теки");

    public static string AddTypedFolderButton => T("Add", "Добавить", "Додати");

    public static string AddTypedFolderTip => T("Add the typed folder path to the list.", "Добавить введённый путь в список.", "Додати введений шлях до списку.");

    public static string RemoveFolderButton => T("Remove", "Убрать", "Прибрати");

    public static string RemoveFolderTip => T("Remove from list (files on disk aren't deleted).", "Убрать из списка (файлы на диске не удаляются).", "Прибрати зі списку (файли на диску не видаляються).");

    public static string AddSuggestionButton => T("Add", "Добавить", "Додати");

    public static string AddSuggestionTip => T("Add this suggested folder.", "Добавить эту папку в список поиска.", "Додати цю теку до списку пошуку.");

    public static string AddAllSuggestionsTip => T("Add all suggested folders.", "Добавить все предложенные папки.", "Додати всі запропоновані теки.");

    public static string NoFoldersText => T("No folders added yet.", "Папки пока не добавлены.", "Теки ще не додано.");

    /// <summary>The folder list in one line: how many folders and which.</summary>
    public static string FoldersSummary(IReadOnlyCollection<string> folders)
    {
        ArgumentNullException.ThrowIfNull(folders);
        return folders.Count == 0
            ? NoFoldersText
            : string.Join(", ", folders);
    }

    public static string FoldersExpanderTip => T("Manage folders to search.", "Управление папками для поиска игр.", "Керування теками для пошуку ігор.");

    // ---------------------------------------------------------------- Search, filters and games

    public static string ScanTip => T("Scan your folders for Epic games (read-only).", "Просканировать папки в поисках игр Epic.", "Просканувати теки в пошуках ігор Epic.");

    public static string CancelScanTip => T("Stop scanning.", "Остановить поиск.", "Зупинити пошук.");

    public static string ScanProgressName => T("Search progress", "Ход поиска", "Перебіг пошуку");

    /// <summary>Header of the collapsed messages about the last search.</summary>
    public static string SearchMessagesHeader(int count) => _currentLanguage switch
    {
        AppLanguage.Ru => $"Заметки ({FormatCount(count)})",
        AppLanguage.Uk => $"Нотатки ({FormatCount(count)})",
        _ => $"Notes ({FormatCount(count)})",
    };

    public static string SearchMessagesTip => T("View search notes and skipped folders.", "Показать заметки поиска и пропущенные папки.", "Показати нотатки пошуку та пропущені теки.");

    public static string FilterAllLabel(int count) => _currentLanguage switch
    {
        AppLanguage.Ru => $"Все ({FormatCount(count)})",
        AppLanguage.Uk => $"Усі ({FormatCount(count)})",
        _ => $"All ({FormatCount(count)})",
    };

    public static string FilterReadyLabel(int count) => _currentLanguage switch
    {
        AppLanguage.Ru => $"Готовы ({FormatCount(count)})",
        AppLanguage.Uk => $"Готові ({FormatCount(count)})",
        _ => $"Ready ({FormatCount(count)})",
    };

    public static string FilterIssuesLabel(int count) => _currentLanguage switch
    {
        AppLanguage.Ru => $"Проблемы ({FormatCount(count)})",
        AppLanguage.Uk => $"Проблеми ({FormatCount(count)})",
        _ => $"Issues ({FormatCount(count)})",
    };

    public static string FilterRegisteredLabel(int count) => _currentLanguage switch
    {
        AppLanguage.Ru => $"В лаунчере ({FormatCount(count)})",
        AppLanguage.Uk => $"У лаунчері ({FormatCount(count)})",
        _ => $"In launcher ({FormatCount(count)})",
    };

    public static string SearchGamesPlaceholder => T("Filter games…", "Поиск игры…", "Пошук гри…");

    public static string SearchGamesName => T("Filter games by title or path", "Поиск по названию или пути игры", "Пошук за назвою або шляхом гри");

    public static string SelectAllReadyLabel => T("Select all ready", "Выбрать все готовые", "Вибрати всі готові");

    public static string NoMatchingGamesText => T(
        "No games match the current filter.",
        "По текущему фильтру игр нет.",
        "За поточним фільтром ігор немає.");

    public static string ResetFiltersButton => T("Show all", "Показать все", "Показати всі");

    public static string FoundGamesTitle => T("Found games", "Найденные игры", "Знайдені ігри");

    public static string NoGamesListedText => T("Games found by scanning appear here.", "Здесь появятся найденные игры.", "Тут з’являться знайдені ігри.");

    public static string SelectGameTip => T("Include this game in the import.", "Включить игру в импорт.", "Додати гру до імпорту.");

    public static string CannotSelectGameTip => T("Can't be imported in its current state. Click row for details.", "Игру нельзя импортировать в текущем состоянии. Нажмите для подробностей.", "Гру не можна імпортувати в поточному стані. Натисніть на рядок, щоб переглянути подробиці.");

    public static string SelectGameName(string title) => T($"Import {title}", $"Импортировать {title}", $"Імпортувати {title}");

    public static string NoGameSelectedText => T("Select a game to inspect its details.", "Выберите игру в списке, чтобы посмотреть детали.", "Виберіть гру у списку, щоб переглянути подробиці.");

    public static string StatusMeaningLabel => T("STATUS DETAILS", "О СТАТУСЕ", "ПРО СТАТУС");

    public static string WhatYouCanDoLabel => T("NEXT STEP", "ЧТО ДАЛЬШЕ", "ЩО ДАЛІ");

    public static string VersionLabel => T("VERSION", "ВЕРСИЯ", "ВЕРСІЯ");

    public static string SizeLabel => T("SIZE", "РАЗМЕР", "РОЗМІР");

    public static string FilesLabel => T("FILES", "ФАЙЛЫ", "ФАЙЛИ");

    public static string OtherEntriesLabel => T("OTHER LAUNCHER ENTRIES", "ДРУГИЕ ЗАПИСИ В ЛАУНЧЕРЕ", "ІНШІ ЗАПИСИ В ЛАУНЧЕРІ");

    public static string AddOnsLabel => T("ADD-ONS (DLC)", "ДОПОЛНЕНИЯ (DLC)", "ДОПОВНЕННЯ (DLC)");

    public static string WarningsLabel => T("SEARCH NOTES", "ЗАМЕТКИ ПОИСКА", "НОТАТКИ ПОШУКУ");

    public static string TitleFromFolderNote => T("Folder name shown (not in launcher catalog).", "Показано имя папки (игры нет в каталоге лаунчера).", "Показано назву теки (гри немає в каталозі лаунчера).");

    public static string CheckFilesTip => T("Verify every file hash against the game manifest (read-only).", "Сверить все файлы с манифестом игры (только чтение).", "Звірити всі файли з маніфестом гри (лише читання).");

    public static string CheckFilesUnavailableText => T("Manifest couldn't be read, so files can't be verified.", "Манифест не читается: проверить файлы невозможно.", "Маніфест не читається: перевірити файли неможливо.");

    /// <summary>Accessible name of a game's status label.</summary>
    public static string StatusBadgeName(GameStatus status) => T($"Status: {StatusLabel(status)}", $"Статус: {StatusLabel(status)}", $"Статус: {StatusLabel(status)}");

    /// <summary>Accessible name of a game's status label, taking the game-name file state into account.</summary>
    public static string StatusBadgeName(GameStatus status, MancpnState mancpnState) => T($"Status: {StatusLabel(status, mancpnState)}", $"Статус: {StatusLabel(status, mancpnState)}", $"Статус: {StatusLabel(status, mancpnState)}");

    // ---------------------------------------------------------------- Import and undo on the main screen

    public static string ImportSelectedButton => T("Import", "Импортировать", "Імпортувати");

    public static string ImportSelectedButtonWithCount(int count) => count > 0
        ? _currentLanguage switch
        {
            AppLanguage.Ru => $"Импортировать ({FormatCount(count)})",
            AppLanguage.Uk => $"Імпортувати ({FormatCount(count)})",
            _ => $"Import ({FormatCount(count)})",
        }
        : ImportSelectedButton;

    public static string ImportSelectedTip => T("Preview the import plan and confirm.", "Показать план импорта и подтвердить.", "Показати план імпорту та підтвердити.");

    public static string UndoImportTip => T("Preview undo steps and confirm.", "Показать план отмены и подтвердить.", "Показати план скасування та підтвердити.");

    public static string CleanUpLeftoversTip => T("Review leftover folders before moving to Recycle Bin.", "Проверить старые папки перед отправкой в Корзину.", "Перевірити старі теки перед переміщенням до Кошика.");

    // ---------------------------------------------------------------- Import history

    public static string RefreshHistoryButton => T("Refresh", "Обновить", "Оновити");

    public static string RefreshHistoryTip => T("Reload import history.", "Перечитать историю импортов.", "Оновити історію імпортів.");

    public static string HistoryLoadFailedText => T("Couldn't load import history. Click Refresh to retry.", "Не удалось загрузить историю. Нажмите «Обновить».", "Не вдалося завантажити історію. Натисніть «Оновити».");

    public static string HistoryNothingToUndoText => T("Nothing left to undo.", "Отменять больше нечего.", "Більше немає чого скасовувати.");

    // ---------------------------------------------------------------- Operation panel

    public static string OperationPanelName => T("Operation panel", "Панель операции", "Панель операції");

    public static string NothingChangedUntilConfirmNote => T(
        "Nothing is changed until you confirm.",
        "До подтверждения ничего не меняется.",
        "До підтвердження нічого не змінюється.");

    public static string OpKickerImport => T(">>> IMPORT", ">>> ИМПОРТ", ">>> ІМПОРТ");

    public static string OpKickerRollback => T(">>> UNDO IMPORT", ">>> ОТМЕНА ИМПОРТА", ">>> СКАСУВАННЯ ІМПОРТУ");

    public static string OpKickerRecovery => T(">>> RECOVERY", ">>> ВОССТАНОВЛЕНИЕ", ">>> ВІДНОВЛЕННЯ");

    public static string OpKickerDismiss => T(">>> BACKUP TO RECYCLE BIN", ">>> БЭКАП В КОРЗИНУ", ">>> БЕКАП ДО КОШИКА");

    public static string OpKickerCleanup => T(">>> LEFTOVER FOLDERS", ">>> СТАРЫЕ ПАПКИ", ">>> СТАРІ ТЕКИ");

    public static string OpKickerFileCheck => T(">>> FILE VERIFICATION", ">>> ПРОВЕРКА ФАЙЛОВ", ">>> ПЕРЕВІРКА ФАЙЛІВ");

    public static string PlannedGamesLabel => T("GAMES TO ADD", "ИГРЫ К ДОБАВЛЕНИЮ", "БУДЕ ДОДАНО");

    public static string ConfirmNotesLabel => T("BEFORE YOU CONFIRM", "ВАЖНО", "ВАЖЛИВО");

    public static string WhatWillBeDoneLabel => T("PLANNED STEPS", "ЧТО БУДЕТ СДЕЛАНО", "ЩО БУДЕ ЗРОБЛЕНО");

    public static string WhatHappenedLabel => T("RESULTS", "РЕЗУЛЬТАТ", "РЕЗУЛЬТАТ");

    public static string FoldersLabel => T("FOLDERS", "ПАПКИ", "ТЕКИ");

    public static string ProblemFilesLabel => T("DIFFERING FILES", "ПРОБЛЕМНЫЕ ФАЙЛЫ", "ПРОБЛЕМНІ ФАЙЛИ");

    public static string CannotStopNote => T("Can't be stopped once started.", "После запуска операцию нельзя остановить.", "Після запуску операцію не можна зупинити.");

    public static string ProgressName => T("Progress", "Прогресс", "Прогрес");

    public static string CurrentFileLabel => T("READING", "ПРОВЕРКА ФАЙЛА", "ПЕРЕВІРКА ФАЙЛУ");

    public static string ConfirmImportTip => T("Start importing selected games.", "Начать импорт выбранных игр.", "Почати імпорт вибраних ігор.");

    public static string ConfirmUndoTip => T("Start undoing this import.", "Начать отмену этого импорта.", "Почати скасування цього імпорту.");

    public static string ConfirmRecoveryTip => T("Start recovering this unfinished import.", "Начать восстановление прерванного импорта.", "Почати відновлення перерваного імпорту.");

    public static string ConfirmDismissTip => T("Move backup folder to the Recycle Bin.", "Отправить папку бэкапа в Корзину.", "Перемістити теку бекапу до Кошика.");

    public static string ConfirmCleanupTip => T("Move marked folders to the Recycle Bin.", "Отправить отмеченные папки в Корзину.", "Перемістити позначені теки до Кошика.");

    public static string CancelOperationTip => T("Close without making changes.", "Закрыть без изменений.", "Закрити без змін.");

    public static string ClosePanelTip => T("Close panel.", "Закрыть панель.", "Закрити панель.");

    public static string CheckAgainTip => T("Run checks again.", "Проверить ещё раз.", "Перевірити ще раз.");

    public static string StopFileCheckTip => T("Stop file verification.", "Остановить проверку файлов.", "Зупинити перевірку файлів.");
}
