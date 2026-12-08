using System.Globalization;
using EgsLibraryImporter.Core.Catalog;
using EgsLibraryImporter.Core.Eosh;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Scanning;
using EgsLibraryImporter.Presentation.Folders;
using EgsLibraryImporter.Presentation.Importing;
using EgsLibraryImporter.Presentation.Launcher;
using EgsLibraryImporter.Presentation.Recovery;
using EgsLibraryImporter.Presentation.Scanning;

namespace EgsLibraryImporter.Presentation.Text;

/// <summary>
/// Every user-facing text in the window, localized in English, Russian and Ukrainian. Core texts (reasons, warnings,
/// errors) are never used as main copy; they only go into technical details.
/// </summary>
public static partial class UiText
{
    private static AppLanguage _currentLanguage = AppLanguage.En;

    public static AppLanguage CurrentLanguage => _currentLanguage;

    /// <summary>Culture used to format numbers, file sizes and timestamps.</summary>
    private static CultureInfo Culture => AppLanguages.GetCulture(_currentLanguage);

    public static void SetLanguage(AppLanguage language)
    {
        _currentLanguage = language;
    }

    private static string T(string en, string ru, string uk) => _currentLanguage switch
    {
        AppLanguage.Ru => ru,
        AppLanguage.Uk => uk,
        _ => en,
    };

    private static string PluralWord(
        int count,
        string enOne,
        string enMany,
        string ruOne,
        string ruFew,
        string ruMany,
        string ukOne,
        string ukFew,
        string ukMany)
    {
        if (_currentLanguage == AppLanguage.En)
        {
            return count == 1 ? enOne : enMany;
        }

        var abs = Math.Abs(count);
        var mod10 = abs % 10;
        var mod100 = abs % 100;
        var form = mod10 == 1 && mod100 != 11 ? 0
            : mod10 is >= 2 and <= 4 && mod100 is < 12 or > 14 ? 1
            : 2;

        return _currentLanguage == AppLanguage.Ru
            ? form switch { 0 => ruOne, 1 => ruFew, _ => ruMany }
            : form switch { 0 => ukOne, 1 => ukFew, _ => ukMany };
    }

    private static string Plural(
        int count,
        string enOne,
        string enMany,
        string ruOne,
        string ruFew,
        string ruMany,
        string ukOne,
        string ukFew,
        string ukMany) =>
        FormatCount(count) + " " + PluralWord(count, enOne, enMany, ruOne, ruFew, ruMany, ukOne, ukFew, ukMany);

    private static bool IsSlavicOne(int count)
    {
        var abs = Math.Abs(count);
        return abs % 10 == 1 && abs % 100 != 11;
    }

    private static bool IsSlavicFew(int count)
    {
        var abs = Math.Abs(count);
        var mod10 = abs % 10;
        var mod100 = abs % 100;
        return mod10 is >= 2 and <= 4 && mod100 is < 12 or > 14;
    }

    // ---------------------------------------------------------------- General

    public static string UnexpectedErrorTitle => T(
        "Something went wrong",
        "Что-то пошло не так",
        "Щось пішло не так");

    public static string UnexpectedErrorMessage => T(
        "This step stopped due to an unexpected error. Try again, or check the technical details.",
        "Этот шаг остановился из-за неожиданной ошибки. Попробуйте ещё раз или откройте технические детали.",
        "Цей крок зупинився через неочікувану помилку. Спробуйте ще раз або відкрийте технічні подробиці.");

    public static Notification UnexpectedError(Exception exception) =>
        new(NotificationSeverity.Error, UnexpectedErrorTitle, UnexpectedErrorMessage, exception.ToString());

    public static string ActivityStarting => T("Getting ready…", "Подготовка…", "Підготовка…");

    public static string ActivityLoadingSettings => T("Loading folders…", "Загрузка списка папок…", "Завантаження списку тек…");

    public static string ActivityCheckingLauncher => T("Checking Epic Games Launcher…", "Проверка Epic Games Launcher…", "Перевірка Epic Games Launcher…");

    public static string ActivityCheckingInterrupted => T("Checking unfinished imports…", "Проверка незавершённых импортов…", "Перевірка незавершених імпортів…");

    public static string ActivityScanning => T("Searching for games…", "Поиск игр…", "Пошук ігор…");

    public static string ActivityClosingLauncher => T("Closing Epic Games Launcher…", "Закрытие Epic Games Launcher…", "Закриття Epic Games Launcher…");

    public static string ActivityChangingLanguage => T("Switching language…", "Смена языка…", "Зміна мови…");

    // ---------------------------------------------------------------- Formatting

    /// <summary>Size in binary units (1 KB = 1024 bytes, matching Windows Explorer).</summary>
    public static string FormatSize(long bytes)
    {
        if (bytes < 0)
        {
            bytes = 0;
        }

        if (bytes < 1024)
        {
            var unitBytes = _currentLanguage switch
            {
                AppLanguage.Ru => "Б",
                AppLanguage.Uk => "Б",
                _ => "bytes",
            };
            return string.Format(Culture, "{0:N0} {1}", bytes, unitBytes);
        }

        string[] units = _currentLanguage switch
        {
            AppLanguage.Ru => ["КБ", "МБ", "ГБ", "ТБ", "ПБ"],
            AppLanguage.Uk => ["КБ", "МБ", "ГБ", "ТБ", "ПБ"],
            _ => ["KB", "MB", "GB", "TB", "PB"],
        };

        double value = bytes;
        var unit = -1;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return string.Format(Culture, value >= 100 ? "{0:N0} {1}" : "{0:N1} {1}", value, units[unit]);
    }

    public static string FormatCount(int count) => count.ToString("N0", Culture);

    public static string FormatTime(DateTime localTime) => localTime.ToString("g", Culture);

    public static string UnknownTime => T("unknown time", "неизвестное время", "невідомий час");

    private static string Lines(IEnumerable<string> lines) => string.Join(Environment.NewLine, lines);

    public static string TechnicalLine(string label, string value) => label + ": " + value;

    // ---------------------------------------------------------------- Launcher

    public static string LauncherBannerTitle(LauncherState state) => state switch
    {
        LauncherState.NotRunning => T("Launcher closed", "Лаунчер закрыт", "Лаунчер закрито"),
        LauncherState.Running or LauncherState.ConfirmingClose => T("Launcher running", "Лаунчер запущен", "Лаунчер запущено"),
        LauncherState.CheckFailed => T("Can't check launcher", "Не удалось проверить лаунчер", "Не вдалося перевірити лаунчер"),
        LauncherState.Closing => T("Closing launcher…", "Закрываем лаунчер…", "Закриваємо лаунчер…"),
        _ => T("Checking launcher…", "Проверяем лаунчер…", "Перевіряємо лаунчер…"),
    };

    public static string LauncherBannerText(LauncherState state) => state switch
    {
        LauncherState.NotRunning => LauncherClosedText,
        LauncherState.Running or LauncherState.ConfirmingClose => T(
            "Close Epic Games Launcher before importing so it doesn't overwrite the installed games list. Use Close launcher or quit it from its icon next to the clock.",
            "Закройте Epic Games Launcher перед импортом, чтобы он не перезаписал список игр. Нажмите «Закрыть лаунчер» или закройте его через значок рядом с часами.",
            "Закрийте Epic Games Launcher перед імпортом, щоб він не перезаписав список ігор. Натисніть «Закрити лаунчер» або закрийте його через значок біля годинника."),
        LauncherState.CheckFailed => T(
            "Couldn't check if the launcher is running. Importing stays locked for safety. Try checking again.",
            "Не удалось определить, запущен ли лаунчер. Импорт заблокирован для безопасности. Попробуйте проверить ещё раз.",
            "Не вдалося визначити, чи запущений лаунчер. Імпорт заблоковано задля безпеки. Спробуйте перевірити ще раз."),
        LauncherState.Closing => T("Please wait, this usually takes a few seconds.", "Подождите, обычно это занимает пару секунд.", "Зачекайте, зазвичай це триває кілька секунд."),
        _ => T("Checking whether Epic Games Launcher is running.", "Проверяем, запущен ли Epic Games Launcher.", "Перевіряємо, чи запущений Epic Games Launcher."),
    };

    public static NotificationSeverity LauncherBannerSeverity(LauncherState state) => state switch
    {
        LauncherState.NotRunning => NotificationSeverity.Success,
        LauncherState.Running or LauncherState.ConfirmingClose => NotificationSeverity.Warning,
        LauncherState.CheckFailed => NotificationSeverity.Error,
        _ => NotificationSeverity.Info,
    };

    /// <summary>The launcher is closed; it says nothing about other reasons that may still block an import.</summary>
    public static string LauncherClosedText => T(
        "The launcher is closed. After importing, open it again to see the added games.",
        "Лаунчер закрыт. После импорта откройте его снова, чтобы увидеть добавленные игры.",
        "Лаунчер закрито. Після імпорту відкрийте його знову, щоб побачити додані ігри.");

    public static string LauncherRunningProcesses(IEnumerable<string> names) =>
        T("Running: ", "Запущено: ", "Запущено: ") + JoinNames(names);

    public static string CloseLauncherButton => T("Close launcher", "Закрыть лаунчер", "Закрити лаунчер");

    public static string CheckLauncherAgainButton => T("Check again", "Проверить снова", "Перевірити знову");

    public static string LauncherConfirmTitle => T("Close Epic Games Launcher?", "Закрыть Epic Games Launcher?", "Закрити Epic Games Launcher?");

    public static string LauncherConfirmText => T(
        "Active downloads and updates will pause and can be resumed later. If a game is running, close the game first.",
        "Текущие загрузки и обновления остановятся, их можно продолжить позже. Если запущена игра, сначала закройте её.",
        "Поточні завантаження й оновлення призупиняться, їх можна буде відновити пізніше. Якщо запущена гра, спочатку закрийте її.");

    public static string LauncherConfirmButton => T("Close now", "Закрыть", "Закрити");

    public static string LauncherCancelButton => T("Keep open", "Оставить", "Залишити");

    public static Notification LauncherCloseOutcome(LauncherCloseResult result)
    {
        var details = LauncherCloseDetails(result);
        var otherNames = JoinNames((result.OtherProcesses.Count > 0 ? result.OtherProcesses : result.Remaining).Select(p => p.Name));
        var remainingNames = JoinNames(result.Remaining.Select(p => p.Name));
        return result.Status switch
        {
            LauncherCloseStatus.Closed => new Notification(
                NotificationSeverity.Success,
                T("Launcher closed", "Лаунчер закрыт", "Лаунчер закрито"),
                LauncherClosedText,
                details),
            LauncherCloseStatus.OtherProcessesRunning => new Notification(
                NotificationSeverity.Warning,
                T("Launcher wasn't closed", "Лаунчер не закрыт", "Лаунчер не закрито"),
                T(
                    $"Another program started from the launcher is running ({otherNames}). Close it first, then try again.",
                    $"Запущена программа из лаунчера ({otherNames}), скорее всего игра. Сначала закройте её и повторите попытку.",
                    $"Запущено програму з лаунчера ({otherNames}), найімовірніше гру. Спочатку закрийте її та повторіть спробу."),
                details),
            LauncherCloseStatus.Timeout => new Notification(
                NotificationSeverity.Warning,
                T("Launcher didn't close in time", "Лаунчер не успел закрыться", "Лаунчер не встиг закритися"),
                T(
                    $"Still running: {remainingNames}. Wait a moment and check again, or quit it from its icon next to the clock.",
                    $"Всё ещё работают: {remainingNames}. Подождите немного и проверьте снова или закройте лаунчер через значок рядом с часами.",
                    $"Досі працюють: {remainingNames}. Зачекайте трохи й перевірте знову або закрийте лаунчер через значок біля годинника."),
                details),
            LauncherCloseStatus.AccessDenied => new Notification(
                NotificationSeverity.Error,
                T("Windows denied closing the launcher", "Windows не разрешила закрыть лаунчер", "Windows не дозволила закрити лаунчер"),
                T(
                    "The launcher may be running as administrator. Quit it manually from its icon next to the clock, then check again.",
                    "Возможно, лаунчер запущен от имени администратора. Закройте его вручную через значок рядом с часами и проверьте снова.",
                    "Можливо, лаунчер запущено від імені адміністратора. Закрийте його вручну через значок біля годинника й перевірте знову."),
                details),
            _ => LauncherCloseFailed(details),
        };
    }

    public static Notification LauncherCloseFailed(string? details) => new(
        NotificationSeverity.Error,
        T("Couldn't close the launcher", "Не удалось закрыть лаунчер", "Не вдалося закрити лаунчер"),
        T(
            "Quit the launcher manually from its icon next to the clock, then check again. See technical details for the cause.",
            "Закройте лаунчер вручную через значок рядом с часами и проверьте снова. Причина указана в технических деталях.",
            "Закрийте лаунчер вручну через значок біля годинника й перевірте знову. Причина вказана в технічних подробицях."),
        details);

    private static string? LauncherCloseDetails(LauncherCloseResult result)
    {
        var lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(result.Error))
        {
            lines.Add(TechnicalLine(DetailError, result.Error));
        }

        foreach (var process in result.OtherProcesses)
        {
            lines.Add(TechnicalLine(T("Other program", "Другая программа", "Інша програма"), ProcessText(process)));
        }

        foreach (var process in result.Remaining)
        {
            lines.Add(TechnicalLine(T("Still running", "Всё ещё запущено", "Досі запущено"), ProcessText(process)));
        }

        return lines.Count == 0 ? null : Lines(lines);
    }

    private static string ProcessText(EpicProcessInfo process) =>
        string.Format(Culture, T("{0} (PID {1})", "{0} (процесс {1})", "{0} (процес {1})"), process.Name, process.ProcessId);

    private static string JoinNames(IEnumerable<string> names)
    {
        var distinct = names.Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return distinct.Count == 0 ? T("unknown programs", "неизвестные программы", "невідомі програми") : string.Join(", ", distinct);
    }

    // ---------------------------------------------------------------- Folders

    public static string FoldersTitle => T("Scan folders", "Папки для поиска", "Теки для пошуку");

    public static string FoldersText => T(
        "Add folders where your Epic games are stored. Each folder and its subfolders are only read; nothing is changed.",
        "Укажите папки, где лежат ваши игры Epic. Папка и её подпапки только читаются, на диске ничего не меняется.",
        "Додайте теки, де зберігаються ваші ігри Epic. Тека та її підтеки лише читаються, на диску нічого не змінюється.");

    public static string FolderAddMessage(FolderAddOutcome outcome, string? path, string? coveringFolder, IReadOnlyList<string> removed) => outcome switch
    {
        FolderAddOutcome.Empty => T("Enter or choose a folder first.", "Сначала выберите или введите путь к папке.", "Спочатку виберіть або введіть шлях до теки."),
        FolderAddOutcome.NotFullPath => T(
            "Enter a full path starting with a drive letter, e.g. D:\\Epic Games.",
            "Введите полный путь с буквой диска, например D:\\Epic Games.",
            "Введіть повний шлях із літерою диска, наприклад D:\\Epic Games."),
        FolderAddOutcome.InvalidPath => T("Invalid folder path. Check for typos.", "Некорректный путь к папке. Проверьте написание.", "Некоректний шлях до теки. Перевірте написання."),
        FolderAddOutcome.NotFound => T(
            $"Folder {path} doesn't exist. Check the path or connect its drive.",
            $"Папка {path} не найдена. Проверьте путь или подключите нужный диск.",
            $"Теку {path} не знайдено. Перевірте шлях або підключіть потрібний диск."),
        FolderAddOutcome.NotAFolder => T(
            $"{path} is a file, not a folder. Choose the folder with your games.",
            $"{path} — это файл, а не папка. Выберите папку с играми.",
            $"{path} — це файл, а не тека. Виберіть теку з іграми."),
        FolderAddOutcome.AlreadyAdded => T(
            $"{path} is already in the list.",
            $"Папка {path} уже в списке.",
            $"Тека {path} уже є у списку."),
        FolderAddOutcome.CoveredByExisting => T(
            $"{path} is already covered by {coveringFolder} (subfolders are scanned automatically).",
            $"Папка {path} уже входит в {coveringFolder}: подпапки сканируются автоматически.",
            $"Тека {path} уже входить до {coveringFolder}: підтеки скануються автоматично."),
        FolderAddOutcome.AddedReplacingNested => FormatAddedReplacingNested(path, removed),
        FolderAddOutcome.CheckFailed => T($"Couldn't check {path}. Try again.", $"Не удалось проверить {path}. Попробуйте ещё раз.", $"Не вдалося перевірити {path}. Спробуйте ще раз."),
        _ => T($"Added {path}.", $"Добавлена папка {path}.", $"Додано теку {path}."),
    };

    private static string FormatAddedReplacingNested(string? path, IReadOnlyList<string> removed)
    {
        var list = string.Join(", ", removed);
        return _currentLanguage switch
        {
            AppLanguage.Ru => removed.Count == 1
                ? $"Добавлена папка {path}. Вложенная папка ({list}) убрана из списка, но всё равно будет просканирована."
                : $"Добавлена папка {path}. Вложенные папки ({FormatCount(removed.Count)}: {list}) убраны из списка, но всё равно будут просканированы.",
            AppLanguage.Uk => removed.Count == 1
                ? $"Додано теку {path}. Вкладену теку ({list}) прибрано зі списку, але вона все одно скануватиметься."
                : $"Додано теку {path}. Вкладені теки ({FormatCount(removed.Count)}: {list}) прибрано зі списку, але вони все одно скануватимуться.",
            _ => $"Added {path}. Replaced nested {Plural(removed.Count, "folder", "folders", "папка", "папки", "папок", "тека", "теки", "тек")} ({list}); still scanned inside it.",
        };
    }

    public static string FolderRemoved(string path) => T(
        $"Removed {path} from the list. Files on disk weren't touched.",
        $"Папка {path} убрана из списка. Файлы на диске не затронуты.",
        $"Теку {path} прибрано зі списку. Файли на диску не змінено.");

    public static Notification SettingsLoadProblem(string? error) => new(
        NotificationSeverity.Warning,
        T("Couldn't load saved folders", "Не удалось загрузить список папок", "Не вдалося завантажити список тек"),
        T(
            "The settings file is damaged or unreadable, so the list starts empty. It will stay untouched until you edit the folder list.",
            "Файл настроек повреждён или недоступен, поэтому список папок пуст. Файл не изменится, пока вы не отредактируете список папок.",
            "Файл налаштувань пошкоджено або він недоступний, тому список тек порожній. Файл не зміниться, доки ви не відредагуєте список тек."),
        error);

    public static Notification SettingsSaveFailed(string? error) => new(
        NotificationSeverity.Warning,
        T("Couldn't save settings", "Не удалось сохранить настройки", "Не вдалося зберегти налаштування"),
        T(
            "Changes work for this session, but may not persist next time. Check free disk space and try again.",
            "Изменения действуют сейчас, но могут не сохраниться при следующем запуске. Проверьте свободное место на диске.",
            "Зміни діють зараз, але можуть не зберегтися наступного запуску. Перевірте вільне місце на диску."),
        error);

    public static string SuggestionsTitle => T("Suggested by launcher", "Подсказано лаунчером", "Підказки лаунчера");

    public static string SuggestionsText => T(
        "Folders where Epic Games Launcher already has games. Other copies often live next to them.",
        "Папки с играми, которые уже знает лаунчер. Другие игры часто лежат рядом.",
        "Теки з іграми, які вже знає лаунчер. Інші ігри часто лежать поруч.");

    public static string AddAllSuggestionsButton => T("Add all", "Добавить все", "Додати всі");

    // ---------------------------------------------------------------- Scan

    public static string ScanButton => T("Search for games", "Найти игры", "Знайти ігри");

    public static string RescanButton => T("Rescan", "Обновить поиск", "Оновити пошук");

    public static string ScanButtonText(bool hasScannedOnce) => hasScannedOnce ? RescanButton : ScanButton;

    public static string CancelScanButton => T("Stop", "Стоп", "Зупинити");

    public static string ScanStateTitle(ScanState state, bool hasFolders) => state switch
    {
        ScanState.Running => T("Searching for games…", "Ищем игры…", "Шукаємо ігри…"),
        ScanState.Completed => T("Search finished", "Поиск завершён", "Пошук завершено"),
        ScanState.Cancelled => T("Search stopped", "Поиск остановлен", "Пошук зупинено"),
        ScanState.Failed => T("Search failed", "Ошибка поиска", "Помилка пошуку"),
        _ => hasFolders
            ? T("Ready to search", "Готово к поиску", "Готово до пошуку")
            : T("Add a folder to search", "Добавьте папку для поиска", "Додайте теку для пошуку"),
    };

    public static string ScanStateText(ScanState state, bool hasFolders) => state switch
    {
        ScanState.Running => T("Scanning folders read-only.", "Сканируем папки. На диске ничего не меняется.", "Скануємо теки. На диску нічого не змінюється."),
        ScanState.Completed => T("Here is what was found.", "Вот что удалось найти.", "Ось що вдалося знайти."),
        ScanState.Cancelled => T("Search was stopped before finishing. Start it again when ready.", "Поиск был остановлен. Запустите его снова, когда будете готовы.", "Пошук було зупинено. Запустіть його знову, коли будете готові."),
        ScanState.Failed => T("Something went wrong while searching. Nothing was changed. Try again or check technical details.", "Во время поиска произошла ошибка. Ничего не изменено. Попробуйте снова или откройте технические детали.", "Під час пошуку сталася помилка. Нічого не змінено. Спробуйте ще раз або відкрийте технічні подробиці."),
        _ => hasFolders
            ? T("Click Search for games to scan your folders.", "Нажмите «Найти игры», чтобы просканировать папки.", "Натисніть «Знайти ігри», щоб просканувати теки.")
            : T("Choose the folder where your Epic games are stored.", "Выберите папку, в которой хранятся ваши игры Epic.", "Виберіть теку, у якій зберігаються ваші ігри Epic."),
    };

    public static string ScanStarting => T("Starting search…", "Запускаем поиск…", "Запускаємо пошук…");

    public static string ScanProgressText(ScanProgress progress) => progress.Phase switch
    {
        ScanPhase.Analyzing => _currentLanguage switch
        {
            AppLanguage.Ru => $"Проверяем игры… {FormatCount(progress.GamesAnalyzed)} из {FormatCount(progress.GamesFound)}",
            AppLanguage.Uk => $"Перевіряємо ігри… {FormatCount(progress.GamesAnalyzed)} з {FormatCount(progress.GamesFound)}",
            _ => $"Checking games… {FormatCount(progress.GamesAnalyzed)} of {FormatCount(progress.GamesFound)}",
        },
        _ => _currentLanguage switch
        {
            AppLanguage.Ru => $"Проверено папок: {FormatCount(progress.DirectoriesVisited)}, найдено игр: {FormatCount(progress.GamesFound)}",
            AppLanguage.Uk => $"Перевірено тек: {FormatCount(progress.DirectoriesVisited)}, знайдено ігор: {FormatCount(progress.GamesFound)}",
            _ => $"Checked {Plural(progress.DirectoriesVisited, "folder", "folders", "папка", "папки", "папок", "тека", "теки", "тек")}, found {Plural(progress.GamesFound, "game", "games", "игра", "игры", "игр", "гра", "гри", "ігор")}",
        },
    };

    public static string ScanSummary(int total, int importable, int registered, int needAttention)
    {
        if (total == 0)
        {
            return T("No games found.", "Игры не найдены.", "Ігор не знайдено.");
        }

        return _currentLanguage switch
        {
            AppLanguage.Ru => $"Найдено: {FormatCount(total)} · К импорту: {FormatCount(importable)} · В лаунчере: {FormatCount(registered)}"
                              + (needAttention > 0 ? $" · Проблемы: {FormatCount(needAttention)}" : string.Empty),
            AppLanguage.Uk => $"Знайдено: {FormatCount(total)} · Можна імпортувати: {FormatCount(importable)} · У лаунчері: {FormatCount(registered)}"
                              + (needAttention > 0 ? $" · Проблеми: {FormatCount(needAttention)}" : string.Empty),
            _ => $"Found {FormatCount(total)} · Importable: {FormatCount(importable)} · In launcher: {FormatCount(registered)}"
                 + (needAttention > 0 ? $" · Issues: {FormatCount(needAttention)}" : string.Empty),
        };
    }

    public static string ScanResultOutdated => T(
        "Folder list changed since the last scan. Rescan to refresh the list.",
        "Список папок изменился после последнего поиска. Обновите поиск.",
        "Список тек змінився після останнього пошуку. Оновіть пошук.");

    public static Notification ScanFailed(string details) => new(
        NotificationSeverity.Error,
        T("Search failed", "Ошибка поиска", "Помилка пошуку"),
        T(
            "Something went wrong while searching for games. Nothing was changed. Try again or check technical details.",
            "Во время поиска игр произошла ошибка. Ничего не изменено. Попробуйте снова или откройте технические детали.",
            "Під час пошуку ігор сталася помилка. Нічого не змінено. Спробуйте ще раз або відкрийте технічні подробиці."),
        details);

    public static Notification RootIssueNotice(PathIssue issue) => new(
        NotificationSeverity.Warning,
        T("Folder couldn't be scanned", "Не удалось просканировать папку", "Не вдалося просканувати теку"),
        T(
            $"Couldn't scan {issue.Path}. It may be moved, deleted, or on a disconnected drive. Check the folder, or remove it from the list.",
            $"Не удалось открыть {issue.Path}. Возможно, папка перемещена, удалена или диск отключён. Проверьте папку или уберите её из списка.",
            $"Не вдалося відкрити {issue.Path}. Можливо, теку переміщено, видалено або диск відключено. Перевірте теку або приберіть її зі списку."),
        TechnicalLine(issue.Path, issue.Reason));

    public static Notification InaccessibleNotice(IReadOnlyList<PathIssue> issues) => new(
        NotificationSeverity.Warning,
        T("Some folders couldn't be opened", "Часть папок не удалось открыть", "Частину тек не вдалося відкрити"),
        _currentLanguage switch
        {
            AppLanguage.Ru => $"Windows запретила доступ к папкам: {FormatCount(issues.Count)}. Если нужной игры нет в списке, добавьте её папку напрямую.",
            AppLanguage.Uk => $"Windows заборонила доступ до тек: {FormatCount(issues.Count)}. Якщо потрібної гри немає у списку, додайте її теку напряму.",
            _ => $"Windows denied access to {Plural(issues.Count, "folder", "folders", "папка", "папки", "папок", "тека", "теки", "тек")}. If a game is missing, add its folder directly.",
        },
        Lines(issues.Select(i => TechnicalLine(i.Path, i.Reason))));

    public static Notification SkippedNotice(int total, int depthLimitCount, IReadOnlyList<PathIssue> listed) => new(
        NotificationSeverity.Info,
        T("Some folders were skipped", "Часть папок пропущена", "Частину тек пропущено"),
        _currentLanguage switch
        {
            AppLanguage.Ru => $"Пропущено папок: {FormatCount(total)} (ссылки, скрытые системные папки"
                              + (depthLimitCount > 0 ? " и слишком глубокая вложенность" : string.Empty)
                              + "). Если игра не нашлась, добавьте её папку напрямую.",
            AppLanguage.Uk => $"Пропущено тек: {FormatCount(total)} (посилання, приховані системні теки"
                              + (depthLimitCount > 0 ? " та занадто глибока вкладеність" : string.Empty)
                              + "). Якщо гру не знайдено, додайте її теку напряму.",
            _ => $"Skipped {Plural(total, "folder", "folders", "папка", "папки", "папок", "тека", "теки", "тек")}: links (junctions/symlinks), hidden system folders"
                 + (depthLimitCount > 0 ? ", and folders nested too deep" : string.Empty)
                 + ". If a game is missing, add its folder directly.",
        },
        Lines(listed.Select(i => TechnicalLine(i.Path, i.Reason))));

    public static Notification CatalogNotice(CatalogState state, string? error, string path) => new(
        NotificationSeverity.Warning,
        T("Couldn't read launcher game catalog", "Не удалось прочитать каталог игр лаунчера", "Не вдалося прочитати каталог ігор лаунчера"),
        T(
            "Game names, add-ons and account ownership can't be verified right now. Open Epic Games Launcher signed in to your account, wait for the library to load, close it and rescan.",
            "Названия игр, дополнения и принадлежность аккаунту сейчас недоступны. Откройте Epic Games Launcher под вашим аккаунтом, дождитесь загрузки библиотеки, закройте его и обновите поиск.",
            "Назви ігор, доповнення та те, чи є гра на вашому акаунті, зараз перевірити не можна. Відкрийте Epic Games Launcher під вашим акаунтом, дочекайтеся завантаження бібліотеки, закрийте його та оновіть пошук."),
        Lines(new[] { TechnicalLine(T("Catalog file", "Файл каталога", "Файл каталогу"), path), TechnicalLine(DetailReason, error ?? state.ToString()) }));

    public static Notification RegistryUnavailableNotice(string directory) => new(
        NotificationSeverity.Error,
        T("Can't read launcher installed list", "Не удаётся прочитать список установленных игр", "Не вдається прочитати список встановлених ігор"),
        T(
            "Importing is unavailable until the launcher's installed list can be read. Make sure Epic Games Launcher is installed and has been launched at least once, then rescan.",
            "Импорт недоступен, пока не читается список установленных игр лаунчера. Убедитесь, что Epic Games Launcher установлен и запускался хотя бы раз, затем обновите поиск.",
            "Імпорт недоступний, доки не читається список встановлених ігор лаунчера. Переконайтеся, що Epic Games Launcher встановлено й він запускався бодай раз, а потім оновіть пошук."),
        TechnicalLine(T("Installed list folder", "Папка списка игр", "Тека списку ігор"), directory));

    public static Notification UnreadableEntriesNotice(IReadOnlyList<string> fileNames) => new(
        NotificationSeverity.Warning,
        T("Some launcher entries are unreadable", "Часть записей лаунчера не читается", "Частина записів лаунчера не читається"),
        _currentLanguage switch
        {
            AppLanguage.Ru => $"Повреждено записей в списке установленных игр: {FormatCount(fileNames.Count)}. Программа их не трогает; остальные игры можно импортировать.",
            AppLanguage.Uk => $"Пошкоджено записів у списку встановлених ігор: {FormatCount(fileNames.Count)}. Програма їх не чіпає; решту ігор можна імпортувати.",
            _ => $"{Plural(fileNames.Count, "entry", "entries", "запись", "записи", "записей", "запис", "записи", "записів")} in the launcher's installed list couldn't be read. They are left untouched; other games can still be imported.",
        },
        Lines(fileNames));

    public static Notification ScanWarningsNotice(IReadOnlyList<string> warnings) => new(
        NotificationSeverity.Info,
        T("Notes from the search", "Заметки поиска", "Нотатки пошуку"),
        _currentLanguage switch
        {
            AppLanguage.Ru => $"Технических заметок поиска: {FormatCount(warnings.Count)}. Обычно действий не требуется.",
            AppLanguage.Uk => $"Технічних нотаток пошуку: {FormatCount(warnings.Count)}. Зазвичай дій не потрібно.",
            _ => $"Recorded {Plural(warnings.Count, "technical note", "technical notes", "заметка", "заметки", "заметок", "нотатка", "нотатки", "нотаток")}. Usually no action needed.",
        },
        Lines(warnings));

    public static Notification NoGamesNotice => new(
        NotificationSeverity.Info,
        T("No games found", "Игры не найдены", "Ігор не знайдено"),
        T(
            "No Epic games were found in these folders. Add the folder that contains your installed games.",
            "В выбранных папках игры Epic не найдены. Добавьте папку, в которой лежат установленные игры.",
            "У вибраних теках ігор Epic не знайдено. Додайте теку, у якій зберігаються встановлені ігри."));

    // ---------------------------------------------------------------- Games

    public static string StatusLabel(GameStatus status) => status switch
    {
        GameStatus.Ready => T("Ready to import", "Готова к импорту", "Готова до імпорту"),
        GameStatus.ConflictReplaceable => T("Replaces old entry", "Заменит старую запись", "Замінить старий запис"),
        GameStatus.ConflictBlocked => T("Registered elsewhere", "Установлена в другой папке", "Встановлена в іншій теці"),
        GameStatus.IncompleteFiles => T("Files missing", "Не хватает файлов", "Бракує файлів"),
        GameStatus.NotInLibrary => T("Not in library", "Нет в библиотеке", "Немає в бібліотеці"),
        GameStatus.Unidentified => T("Not recognized", "Не распознана", "Не розпізнана"),
        GameStatus.UnsupportedManifest => T("Can't be read", "Не читается", "Не читається"),
        GameStatus.MancpnConflict => T("Conflicting game info", "Конфликт служебного файла", "Конфлікт службового файлу"),
        GameStatus.AlreadyRegistered => T("Already in launcher", "Уже в лаунчере", "Уже в лаунчері"),
        GameStatus.PendingLauncherImport => T("Waiting for launcher start", "Ждёт запуска лаунчера", "Чекає запуску лаунчера"),
        GameStatus.LauncherListUnavailable => T("Launcher list unreadable", "Список лаунчера не читается", "Список лаунчера не читається"),
        GameStatus.LauncherNotFound => T("Launcher not found", "Лаунчер не найден", "Лаунчер не знайдено"),
        _ => status.ToString(),
    };

    public static string StatusLabel(GameStatus status, MancpnState mancpnState) =>
        status == GameStatus.MancpnConflict && mancpnState == MancpnState.Unreadable
            ? T("Game info can't be read", "Служебный файл не читается", "Службовий файл не читається")
            : StatusLabel(status);

    public static string StatusExplanation(GameStatus status) => status switch
    {
        GameStatus.Ready => T(
            "Game recognized and all files are in place. The launcher doesn't list this folder yet.",
            "Игра распознана, все файлы на месте. Лаунчер пока не знает об этой папке.",
            "Гру розпізнано, усі файли на місці. Лаунчер ще не знає про цю теку."),
        GameStatus.ConflictReplaceable => T(
            "The launcher lists this game for an old folder that is unfinished or gone. Importing replaces that entry with this folder.",
            "В лаунчере есть старая запись для другой незавершённой или удалённой папки. Импорт заменит её на эту копию.",
            "У лаунчері є старий запис для іншої незавершеної або видаленої теки. Імпорт замінить його записом для цієї теки."),
        GameStatus.ConflictBlocked => T(
            "The launcher already lists this game in another existing folder, or its entry is damaged.",
            "Лаунчер уже считает эту игру установленной в другой существующей папке, либо её запись повреждена.",
            "Лаунчер уже вважає цю гру встановленою в іншій наявній теці, або її запис пошкоджено."),
        GameStatus.IncompleteFiles => T(
            "Some game files are missing, likely from an unfinished download or incomplete copy.",
            "Часть файлов игры отсутствует: вероятно, загрузка или копирование не завершились.",
            "Частини файлів гри бракує: ймовірно, завантаження або копіювання не завершилося."),
        GameStatus.NotInLibrary => T(
            "Game isn't in the signed-in Epic account's library, or the launcher hasn't synced it yet.",
            "Игры нет в библиотеке текущего аккаунта Epic, либо лаунчер ещё не обновил список.",
            "Гри немає в бібліотеці поточного акаунта Epic, або лаунчер ще не оновив список."),
        GameStatus.Unidentified => T(
            "Couldn't match this folder to a known Epic game.",
            "Не удалось определить, какая игра лежит в этой папке.",
            "Не вдалося зіставити цю теку з відомою грою Epic."),
        GameStatus.UnsupportedManifest => T(
            "The game's manifest file is missing, damaged, or in an unsupported format.",
            "Файл информации об игре (манифест) отсутствует, повреждён или имеет неподдерживаемый формат.",
            "Маніфест гри відсутній, пошкоджений або має непідтримуваний формат."),
        GameStatus.MancpnConflict => T(
            "A small file in this folder that names the game points to a different game. The program never overwrites it.",
            "Служебный файл в этой папке указывает на другую игру. Программа никогда не перезаписывает его автоматически.",
            "Службовий файл у цій теці вказує на іншу гру. Програма ніколи не перезаписує його автоматично."),
        GameStatus.AlreadyRegistered => T(
            "Epic Games Launcher already recognizes this game in this folder.",
            "Epic Games Launcher уже видит эту игру в данной папке.",
            "Epic Games Launcher уже бачить цю гру в цій теці."),
        GameStatus.PendingLauncherImport => T(
            "The file for the launcher is already in place. The launcher adds the game the next time it starts.",
            "Файл для лаунчера уже на месте. Лаунчер добавит игру при следующем запуске.",
            "Файл для лаунчера вже на місці. Лаунчер додасть гру під час наступного запуску."),
        GameStatus.LauncherListUnavailable => T(
            "The launcher's list of installed games can't be read, so it's unknown whether this game is already there.",
            "Не удаётся прочитать список установленных игр лаунчера, поэтому неизвестно, есть ли там уже эта игра.",
            "Не вдається прочитати список встановлених ігор лаунчера, тож невідомо, чи є там уже ця гра."),
        GameStatus.LauncherNotFound => T(
            "Epic Games Launcher's data wasn't found on this computer, so the game can't be added yet.",
            "На этом компьютере не найдены данные Epic Games Launcher, поэтому добавить игру пока нельзя.",
            "На цьому комп’ютері не знайдено даних Epic Games Launcher, тому додати гру поки не можна."),
        _ => status.ToString(),
    };

    public static string StatusExplanation(GameStatus status, MancpnState mancpnState) =>
        status == GameStatus.MancpnConflict && mancpnState == MancpnState.Unreadable
            ? T(
                "A small file in this folder that names the game couldn't be read (it may be in use or inaccessible). The program never overwrites or moves it.",
                "Не удалось прочитать служебный файл в этой папке (возможно, он занят другой программой или нет прав). Программа никогда не перезаписывает и не перемещает его.",
                "Не вдалося прочитати службовий файл у цій теці (можливо, він зайнятий іншою програмою або немає доступу). Програма ніколи не перезаписує й не переміщує його.")
            : StatusExplanation(status);

    public static string StatusAction(GameStatus status) => status switch
    {
        GameStatus.Ready => T(
            "Keep it checked and click Import. The launcher will show it as installed without re-downloading.",
            "Оставьте галочку и нажмите «Импортировать»: лаунчер подхватит игру без повторной загрузки.",
            "Залиште позначку й натисніть «Імпортувати»: лаунчер підхопить гру без повторного завантаження."),
        GameStatus.ConflictReplaceable => T(
            "Check this game to replace the old entry. A backup is created first, and leftover files can be moved to the Recycle Bin afterwards.",
            "Поставьте галочку, если хотите использовать именно эту копию. Перед заменой создаётся бэкап, а старую папку потом можно отправить в Корзину.",
            "Позначте гру, якщо хочете використати саме цю копію. Перед заміною створюється бекап, а стару теку потім можна перемістити до Кошика."),
        GameStatus.ConflictBlocked => T(
            "If you want to use this folder instead, uninstall the other copy in Epic Games Launcher, then rescan.",
            "Если нужна именно эта копия, удалите другую установку в Epic Games Launcher и обновите поиск.",
            "Якщо потрібна саме ця копія, видаліть інше встановлення в Epic Games Launcher та оновіть пошук."),
        GameStatus.IncompleteFiles => T(
            "Finish copying the game or install/repair it in Epic Games Launcher, then rescan.",
            "Докопируйте недостающие файлы или восстановите игру через Epic Games Launcher, затем обновите поиск.",
            "Докопіюйте відсутні файли або відновіть гру через Epic Games Launcher, а потім оновіть пошук."),
        GameStatus.NotInLibrary => T(
            "Sign in to Epic Games Launcher with the account that owns the game, let the library load, close it and rescan.",
            "Войдите в Epic Games Launcher под аккаунтом владельца игры, дождитесь загрузки библиотеки, закройте лаунчер и обновите поиск.",
            "Увійдіть в Epic Games Launcher під акаунтом власника гри, дочекайтеся завантаження бібліотеки, закрийте лаунчер та оновіть пошук."),
        GameStatus.Unidentified => T(
            "Open Epic Games Launcher signed in to your account to refresh its catalog, close it and rescan.",
            "Откройте Epic Games Launcher под своим аккаунтом, чтобы обновить каталог, закройте его и повторите поиск.",
            "Відкрийте Epic Games Launcher під своїм акаунтом, щоб оновити каталог, закрийте його й оновіть пошук."),
        GameStatus.UnsupportedManifest => T(
            "This folder can't be imported. Install or repair the game in Epic Games Launcher.",
            "Эту папку импортировать нельзя. Установите или восстановите игру через Epic Games Launcher.",
            "Цю теку не можна імпортувати. Встановіть або відновіть гру через Epic Games Launcher."),
        GameStatus.MancpnConflict => T(
            "If this folder really holds this game, move the conflicting file (named in technical details) out of the folder and rescan.",
            "Если в папке точно эта игра, перенесите конфликтующий служебный файл (указан в технических деталях) из папки и обновите поиск.",
            "Якщо в теці точно ця гра, перемістіть конфліктний службовий файл (вказано в технічних подробицях) з теки та оновіть пошук."),
        GameStatus.AlreadyRegistered => T(
            "Nothing to do. If the launcher doesn't show the game, restart it.",
            "Ничего делать не нужно. Если игра не видна в лаунчере, перезапустите его.",
            "Нічого робити не потрібно. Якщо гри не видно в лаунчері, перезапустіть його."),
        GameStatus.PendingLauncherImport => Eglv2LauncherStartHint,
        GameStatus.LauncherListUnavailable => T(
            "Start Epic Games Launcher once, close it and search again. The note at the top tells more.",
            "Запустите Epic Games Launcher, закройте его и повторите поиск. Подробнее — в сообщении вверху.",
            "Запустіть Epic Games Launcher, закрийте його й повторіть пошук. Докладніше — у повідомленні вгорі."),
        GameStatus.LauncherNotFound => T(
            "Install Epic Games Launcher, start it, sign in, close it and search again.",
            "Установите Epic Games Launcher, запустите его, войдите в аккаунт, закройте и повторите поиск.",
            "Встановіть Epic Games Launcher, запустіть його, увійдіть в акаунт, закрийте та повторіть пошук."),
        _ => status.ToString(),
    };

    public static string StatusAction(GameStatus status, MancpnState mancpnState) =>
        status == GameStatus.MancpnConflict && mancpnState == MancpnState.Unreadable
            ? T(
                "Close any program using this file (named in technical details), check read permissions, then search again.",
                "Закройте программы, которые могут держать этот служебный файл (имя есть в технических деталях), проверьте права чтения и обновите поиск.",
                "Закрийте програми, які можуть використовувати цей службовий файл (назва є в технічних подробицях), перевірте права читання та оновіть пошук.")
            : StatusAction(status);

    public static string FilesSummary(FileCheckResult files)
    {
        if (files.IsComplete)
        {
            return _currentLanguage switch
            {
                AppLanguage.Ru => $"Все на месте ({FormatCount(files.TotalFiles)}).",
                AppLanguage.Uk => $"Усі на місці ({FormatCount(files.TotalFiles)}).",
                _ => files.TotalFiles == 1 ? "All 1 file is in place." : $"All {FormatCount(files.TotalFiles)} files are in place.",
            };
        }

        var parts = new List<string>();
        if (files.MissingCount > 0)
        {
            parts.Add(_currentLanguage switch
            {
                AppLanguage.Ru => $"Не хватает файлов: {FormatCount(files.MissingCount)} из {FormatCount(files.TotalFiles)} ({FormatSize(files.MissingBytes)}).",
                AppLanguage.Uk => $"Бракує файлів: {FormatCount(files.MissingCount)} з {FormatCount(files.TotalFiles)} ({FormatSize(files.MissingBytes)}).",
                _ => $"{FormatCount(files.MissingCount)} of {FormatCount(files.TotalFiles)} {(files.TotalFiles == 1 ? "file" : "files")} {(files.MissingCount == 1 ? "is" : "are")} missing ({FormatSize(files.MissingBytes)}).",
            });
        }

        if (files.SizeMismatchCount > 0)
        {
            parts.Add(_currentLanguage switch
            {
                AppLanguage.Ru => $"Файлов другого размера: {FormatCount(files.SizeMismatchCount)} из {FormatCount(files.TotalFiles)}.",
                AppLanguage.Uk => $"Файлів іншого розміру: {FormatCount(files.SizeMismatchCount)} з {FormatCount(files.TotalFiles)}.",
                _ => $"{FormatCount(files.SizeMismatchCount)} of {FormatCount(files.TotalFiles)} {(files.TotalFiles == 1 ? "file" : "files")} {(files.SizeMismatchCount == 1 ? "has" : "have")} a different size.",
            });
        }

        return string.Join(" ", parts);
    }

    public static string FilesShortSummary(FileCheckResult? files)
    {
        if (files is null)
        {
            return "-";
        }

        if (files.IsComplete)
        {
            return T("All intact", "Все на месте", "Усі на місці");
        }

        if (files.MissingCount > 0)
        {
            return _currentLanguage switch
            {
                AppLanguage.Ru => $"Не хватает: {FormatCount(files.MissingCount)}",
                AppLanguage.Uk => $"Бракує: {FormatCount(files.MissingCount)}",
                _ => $"{FormatCount(files.MissingCount)} missing",
            };
        }

        return _currentLanguage switch
        {
            AppLanguage.Ru => $"Другой размер: {FormatCount(files.SizeMismatchCount)}",
            AppLanguage.Uk => $"Інший розмір: {FormatCount(files.SizeMismatchCount)}",
            _ => $"{FormatCount(files.SizeMismatchCount)} changed",
        };
    }

    public static string RegistryEntryState(string state) =>
        string.Equals(state, EgiStates.Installed, StringComparison.OrdinalIgnoreCase)
            ? T("Installed", "Установлена", "Встановлена")
        : string.Equals(state, EgiStates.Incomplete, StringComparison.OrdinalIgnoreCase)
            ? T("Unfinished download/install", "Незавершённая загрузка или установка", "Незавершене завантаження або встановлення")
        : state;

    public static string RegistryEntryFolder(RegistryMatch match) =>
        match.DirIsUntrusted ? T("Not checked (outside local drives)", "Не проверена (не локальный диск)", "Не перевірено (не локальний диск)")
        : match.DirExists ? T("Folder exists", "Папка существует", "Тека існує")
        : T("Folder no longer exists", "Папка больше не существует", "Тека більше не існує");

    public static string ReplacementNote(IReadOnlyList<string> replacedFolders) => T(
        $"Importing replaces the launcher entry for {string.Join(", ", replacedFolders)} (backed up first). Old files stay untouched and can be moved to the Recycle Bin afterwards.",
        $"Импорт заменит запись для {string.Join(", ", replacedFolders)} (с предварительным бэкапом). Старые файлы не трогаются, их можно отправить в Корзину после импорта.",
        $"Імпорт замінить запис для {string.Join(", ", replacedFolders)} (із попереднім бекапом). Старі файли не змінюються, їх можна перемістити до Кошика після імпорту.");

    public static string AddOnUnknownName => T("Add-on (name unknown)", "Дополнение (без названия)", "Доповнення (без назви)");

    public static string AddOnRegistered => T("Enabled in launcher", "Включено в лаунчере", "Увімкнено в лаунчері");

    public static string AddOnNotRegistered => T("Not enabled yet", "Пока не включено", "Ще не увімкнено");

    /// <summary>What to do about add-ons that are not registered (C1: includes restart hint).</summary>
    public static string AddOnHint => T(
        "Add-ons aren't registered automatically. After importing, open Epic Games Launcher, update the game if prompted, then enable the add-on in its add-ons list (files on disk won't be re-downloaded). If the add-ons list is missing, the switch does nothing, or the Update button stays after updating, restart the launcher and try again.",
        "Дополнения не регистрируются автоматически. После импорта откройте Epic Games Launcher, обновите игру при необходимости и включите дополнение в списке: файлы с диска не будут скачиваться заново. Если списка дополнений нет, переключатель не срабатывает или кнопка обновления не исчезает, перезапустите лаунчер и попробуйте снова.",
        "Доповнення не реєструються автоматично. Після імпорту відкрийте Epic Games Launcher, за потреби оновіть гру й увімкніть доповнення у списку: файли, які вже є на диску, повторно не завантажуватимуться. Якщо списку доповнень немає, перемикач не спрацьовує або кнопка оновлення не зникає, перезапустіть лаунчер і спробуйте ще раз.");

    public static string DetailFolder => T("Folder", "Папка", "Тека");

    public static string DetailReason => T("Reason", "Причина", "Причина");

    public static string DetailCatalogIds => T("Catalog IDs (namespace / item / app)", "ID каталога (namespace / item / app)", "ID каталогу (namespace / item / app)");

    public static string DetailIdentifiedBy => T("Identified by", "Определено по", "Визначено за");

    public static string DetailInstallationId => T("Installation ID", "ID установки", "ID встановлення");

    public static string DetailInformationFile => T("Game manifest", "Манифест игры", "Маніфест гри");

    public static string DetailConflictingInfoFile => T("Conflicting game info file", "Конфликтующий служебный файл", "Конфліктний службовий файл");

    public static string DetailUnreadableInfoFile => T("Unreadable game info file", "Нечитаемый служебный файл", "Службовий файл не читається");

    public static string DetailRegisteredEntry => T("Launcher entry for this folder", "Запись лаунчера для этой папки", "Запис лаунчера для цієї теки");

    public static string DetailOtherEntry => T("Launcher entry for another folder", "Запись лаунчера для другой папки", "Запис лаунчера для іншої теки");

    public static string DetailAddOn => T("Add-on", "Дополнение", "Доповнення");

    // ---------------------------------------------------------------- Import availability

    public static string? ImportBlockedReason(ImportBlocker blocker) => blocker switch
    {
        ImportBlocker.None => null,
        ImportBlocker.Busy => T("Wait until the current task finishes.", "Подождите завершения текущей операции.", "Зачекайте завершення поточної операції."),
        ImportBlocker.OtherOperationPending => T(
            "Confirm or cancel the active panel first.",
            "Сначала подтвердите или отмените открытую операцию.",
            "Спочатку підтвердіть або скасуйте відкриту операцію."),
        ImportBlocker.NotScanned => T("Add a folder and scan for games first.", "Сначала добавьте папку и выполните поиск игр.", "Спочатку додайте теку й виконайте пошук ігор."),
        ImportBlocker.RegistryUnavailable => T(
            "Can't read the launcher's installed games list.",
            "Не удаётся прочитать список установленных игр лаунчера.",
            "Не вдається прочитати список встановлених ігор лаунчера."),
        ImportBlocker.InterruptedImport => T(
            "Recover the unfinished import above before importing new games.",
            "Сначала завершите восстановление прерванного импорта выше.",
            "Спочатку завершіть відновлення перерваного імпорту вище."),
        ImportBlocker.InterruptedImportsNotChecked => T(
            "Couldn't check unfinished imports. Try checking again above.",
            "Не удалось проверить незавершённые импорты. Повторите проверку выше.",
            "Не вдалося перевірити незавершені імпорти. Повторіть перевірку вище."),
        ImportBlocker.LauncherRunning => T("Close Epic Games Launcher first.", "Сначала закройте Epic Games Launcher.", "Спочатку закрийте Epic Games Launcher."),
        ImportBlocker.LauncherCheckPending => T("The app is still checking Epic Games Launcher…", "Проверяем Epic Games Launcher…", "Перевіряємо Epic Games Launcher…"),
        ImportBlocker.LauncherCheckFailed => T("Couldn't check Epic Games Launcher. Check again.", "Не удалось проверить Epic Games Launcher. Проверьте снова.", "Не вдалося перевірити Epic Games Launcher. Перевірте знову."),
        ImportBlocker.NothingSelected => T("Select at least one game to import.", "Отметьте хотя бы одну игру для импорта.", "Позначте хоча б одну гру для імпорту."),
        _ => blocker.ToString(),
    };

    public static string SelectionSummary(int selected, int importable) => _currentLanguage switch
    {
        AppLanguage.Ru => $"Выбрано {FormatCount(selected)} из {FormatCount(importable)}",
        AppLanguage.Uk => $"Вибрано {FormatCount(selected)} з {FormatCount(importable)}",
        _ => $"{FormatCount(selected)} of {FormatCount(importable)} selected",
    };

    public static string SelectionSummaryWithSize(int selected, long totalBytes)
    {
        if (selected <= 0)
        {
            return T(
                "Check the games you want to add to the launcher.",
                "Отметьте игры, которые нужно добавить в лаунчер.",
                "Позначте ігри, які потрібно додати до лаунчера.");
        }

        var countText = Plural(selected, "game", "games", "игра", "игры", "игр", "гра", "гри", "ігор");
        var sizePart = totalBytes > 0 ? $" · {FormatSize(totalBytes)}" : string.Empty;
        return _currentLanguage switch
        {
            AppLanguage.Ru => $"Выбрано: {countText}{sizePart}",
            AppLanguage.Uk => $"Вибрано: {countText}{sizePart}",
            _ => $"Selected: {countText}{sizePart}",
        };
    }

    /// <summary>D3: note shown under selection summary when selected games are hidden by active filter or search.</summary>
    public static string HiddenByFilterText(int count) => _currentLanguage switch
    {
        AppLanguage.Ru => IsSlavicOne(count)
            ? $"из них {FormatCount(count)} скрыта фильтром"
            : IsSlavicFew(count)
                ? $"из них {FormatCount(count)} скрыты фильтром"
                : $"из них {FormatCount(count)} скрыто фильтром",
        AppLanguage.Uk => IsSlavicOne(count)
            ? $"з них {FormatCount(count)} прихована фільтром"
            : IsSlavicFew(count)
                ? $"з них {FormatCount(count)} приховані фільтром"
                : $"з них {FormatCount(count)} приховано фільтром",
        _ => $"{FormatCount(count)} of them hidden by the filter",
    };

    // ---------------------------------------------------------------- Interrupted imports

    public static string InterruptedTitle(InterruptedImportKind kind) => kind switch
    {
        InterruptedImportKind.Interrupted => T("An import didn't finish", "Прошлый импорт не завершился", "Попередній імпорт не завершився"),
        _ => T("A backup needs checking", "Бэкап требует проверки", "Бекап потребує перевірки"),
    };

    public static string InterruptedText(InterruptedImportKind kind, string timeText) => kind switch
    {
        InterruptedImportKind.Interrupted => T(
            $"An import from {timeText} was interrupted. Recover it to undo any partial changes (completed games are kept). New imports stay locked until recovered.",
            $"Импорт от {timeText} прервался на середине. Восстановление откатит неполные изменения и сохранит успешно добавленные игры. Новые импорты разблокируются после восстановления.",
            $"Імпорт від {timeText} перервано. Відновлення скасує неповні зміни й збереже успішно додані ігри. Нові імпорти розблокуються після відновлення."),
        _ => T(
            $"Found a backup from {timeText} whose record can't be read, so it isn't known what that import changed. Moving this backup to the Recycle Bin unlocks imports without changing the launcher; the folder holds a copy of the launcher's list from before that import.",
            $"Найден бэкап от {timeText} с нечитаемым журналом — неизвестно, что именно успел изменить тот импорт. Перемещение бэкапа в Корзину ничего не исправляет в лаунчере, а лишь снимает блокировку; в папке лежит копия списка лаунчера до того импорта.",
            $"Знайдено бекап від {timeText}, журнал якого не читається — невідомо, що саме встиг змінити той імпорт. Переміщення бекапу до Кошика нічого не виправляє в лаунчері, а лише знімає блокування; у теці лежить копія списку лаунчера до того імпорту."),
    };

    public static string InterruptedDetails(string folder, string? error) =>
        error is null
            ? TechnicalLine(DetailBackupFolder, folder)
            : Lines(new[] { TechnicalLine(DetailBackupFolder, folder), TechnicalLine(DetailReason, error) });

    public static Notification InterruptedCheckFailed(Exception exception) => new(
        NotificationSeverity.Warning,
        T("Couldn't check unfinished imports", "Не удалось проверить незавершённые импорты", "Не вдалося перевірити незавершені імпорти"),
        T(
            "Couldn't inspect the backups folder, so importing stays locked for safety. Try checking again.",
            "Не удалось проверить папку бэкапов, поэтому импорт временно заблокирован. Повторите проверку.",
            "Не вдалося перевірити теку бекапів, тому імпорт тимчасово заблоковано. Повторіть перевірку."),
        exception.ToString());
}
