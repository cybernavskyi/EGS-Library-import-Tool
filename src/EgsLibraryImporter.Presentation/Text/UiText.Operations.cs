using EgsLibraryImporter.Core;
using EgsLibraryImporter.Core.Importing;

namespace EgsLibraryImporter.Presentation.Text;

/// <summary>Localized texts for import, undo (rollback) and import history.</summary>
public static partial class UiText
{
    // ---------------------------------------------------------------- Activities

    public static string ActivityPreparingImport => T("Preparing import…", "Подготовка импорта…", "Підготовка імпорту…");

    public static string ActivityImporting => T("Importing games…", "Импорт игр…", "Імпорт ігор…");

    public static string ActivityCheckingUndo => T("Checking undo plan…", "Проверка отмены…", "Перевіряємо план скасування…");

    public static string ActivityUndoing => T("Undoing import…", "Отмена импорта…", "Скасування імпорту…");

    public static string ActivityLoadingHistory => T("Loading history…", "Загрузка истории…", "Завантаження історії…");

    public static string ActivityUpdatingAfterOperation => T("Refreshing game list…", "Обновление списка игр…", "Оновлення списку ігор…");

    // ---------------------------------------------------------------- Shared

    /// <summary>The game's name; falls back to the folder name when missing from the catalog.</summary>
    public static string GameName(string? title, string? directory)
    {
        if (!string.IsNullOrWhiteSpace(title))
        {
            return title;
        }

        if (string.IsNullOrWhiteSpace(directory))
        {
            return T("Unknown game", "Неизвестная игра", "Невідома гра");
        }

        var folder = Path.GetFileName(Path.TrimEndingDirectorySeparator(directory));
        return string.IsNullOrWhiteSpace(folder) ? directory : folder;
    }

    public static string CancelButton => T("Cancel", "Отмена", "Скасувати");

    public static string CloseButton => T("Close", "Закрыть", "Закрити");

    public static string NothingChangedNote => T("Nothing was changed.", "Ничего не изменено.", "Нічого не змінено.");

    public static string RecycleBinMayTakeTime => T(
        "Moving files to the Recycle Bin may take a moment.",
        "Перемещение файлов в Корзину может занять немного времени.",
        "Переміщення файлів до Кошика може зайняти трохи часу.");

    // ---------------------------------------------------------------- Import: plan and confirmation

    public static string ImportPlanningTitle => T("Preparing import…", "Готовим импорт…", "Готуємо імпорт…");

    public static string ImportPlanningText => T(
        "Checking exactly what will be registered. Nothing is changed yet.",
        "Проверяем, что именно будет добавлено. Пока ничего не меняется.",
        "Перевіряємо, що саме буде додано. Поки нічого не змінюється.");

    public static string ImportPlanFailedTitle => T("Couldn't prepare import", "Не удалось подготовить импорт", "Не вдалося підготувати імпорт");

    public static string ImportPlanningErrorText(ImportPlanningErrorKind kind) => kind switch
    {
        ImportPlanningErrorKind.RegistryUnavailable => T(
            "Can't read the launcher's installed games list. Rescan, or make sure Epic Games Launcher has been launched at least once.",
            "Не удаётся прочитать список установленных игр лаунчера. Обновите поиск и убедитесь, что Epic Games Launcher запускался хотя бы раз.",
            "Не вдається прочитати список встановлених ігор лаунчера. Оновіть пошук і переконайтеся, що Epic Games Launcher запускався бодай раз."),
        ImportPlanningErrorKind.RevisionUnavailable => T(
            "The launcher's change counter file couldn't be read. Open Epic Games Launcher once, close it and rescan.",
            "Не удалось прочитать служебный счётчик изменений лаунчера. Откройте Epic Games Launcher один раз, закройте и обновите поиск.",
            "Не вдалося прочитати службовий лічильник змін лаунчера. Відкрийте Epic Games Launcher один раз, закрийте та оновіть пошук."),
        ImportPlanningErrorKind.DuplicateGame => T(
            "Two selected folders hold the same game. Keep only one copy checked and try again.",
            "Две выбранные папки содержат одну и ту же игру. Оставьте галочку только на одной копии и повторите.",
            "Дві вибрані теки містять одну й ту саму гру. Залиште позначку лише на одній копії та повторіть."),
        ImportPlanningErrorKind.ReplacedEntryNotInSnapshot => T(
            "The launcher's list changed since the scan, or an old entry looks unusual. Rescan and try again.",
            "Список игр лаунчера изменился после поиска, или старая запись выглядит нестандартно. Обновите поиск и попробуйте снова.",
            "Список ігор лаунчера змінився після пошуку, або старий запис має нестандартний вигляд. Оновіть пошук і спробуйте знову."),
        _ => kind.ToString(),
    };

    public static string ImportPlanUnexpectedText => T(
        "An unexpected error stopped import preparation. Nothing was changed. Try again or check details.",
        "При подготовке импорта произошла ошибка. Ничего не изменено. Попробуйте снова или откройте технические детали.",
        "Під час підготовки імпорту сталася помилка. Нічого не змінено. Спробуйте ще раз або відкрийте технічні подробиці.");

    public static string ImportConfirmTitle(int count) => _currentLanguage switch
    {
        AppLanguage.Ru => $"Импортировать {Plural(count, "game", "games", "игру", "игры", "игр", "гру", "гри", "ігор")}?",
        AppLanguage.Uk => $"Імпортувати {Plural(count, "game", "games", "игру", "игры", "игр", "гру", "гри", "ігор")}?",
        _ => count == 1 ? "Import 1 game?" : $"Import {FormatCount(count)} games?",
    };

    public static string ImportConfirmText => T(
        "Selected games will be added to Epic Games Launcher without downloading. The games' own files aren't copied, moved or changed; only a small game-name file is written inside .egstore if missing (if an existing one is damaged, it moves to the Recycle Bin and is written anew).",
        "Выбранные игры добавятся в Epic Games Launcher без повторной загрузки. Файлы игр не копируются, не перемещаются и не изменяются; в скрытой папке .egstore при необходимости создаётся лишь небольшой служебный файл (если такой файл уже есть, но повреждён, он уходит в Корзину и записывается заново).",
        "Вибрані ігри додадуться до Epic Games Launcher без повторного завантаження. Файли ігор не копіюються, не переміщуються й не змінюються; у прихованій теці .egstore за потреби створюється лише невеликий службовий файл (якщо такий файл уже є, але пошкоджений, його буде переміщено до Кошика й записано заново).");

    /// <summary>Why the plan shown is no longer valid: the list of games changed while waiting for confirmation.</summary>
    public static Notification ImportPlanOutdated => new(
        NotificationSeverity.Info,
        T("Import cancelled", "Импорт отменён", "Імпорт скасовано"),
        T(
            "The game list changed while waiting for confirmation, so the plan was outdated. Nothing was changed. Start the import again.",
            "Список игр изменился, пока план ждал подтверждения. Ничего не изменено. Запустите импорт заново.",
            "Список ігор змінився, поки план очікував підтвердження. Нічого не змінено. Запустіть імпорт знову."));

    /// <summary>What happens to the launcher's old entry that a game replaces.</summary>
    public static string ImportReplacementText(string oldFolder, bool oldFolderExists) =>
        oldFolderExists
            ? T(
                $"Replaces the old entry for {oldFolder}. That folder stays untouched and can be moved to the Recycle Bin afterwards.",
                $"Заменит старую запись для {oldFolder}. Сама папка не трогается — потом её можно отправить в Корзину.",
                $"Замінить старий запис для {oldFolder}. Сама тека не змінюється — потім її можна перемістити до Кошика.")
            : T(
                $"Replaces the old entry for {oldFolder} (folder no longer exists).",
                $"Заменит старую запись для {oldFolder} (папки уже нет на диске).",
                $"Замінить старий запис для {oldFolder} (теки вже немає на диску).");

    public static string ImportRejectedHeader => T(
        "Skipped selected games:",
        "Эти выбранные игры не будут импортированы:",
        "Ці ігри не буде імпортовано:");

    public static string RejectionText(ImportRejectionKind kind) => kind switch
    {
        ImportRejectionKind.StatusNotImportable => T("Can't be imported in its current state. Rescan to check.", "Нельзя импортировать в текущем состоянии. Обновите поиск.", "Не можна імпортувати в поточному стані. Оновіть пошук."),
        ImportRejectionKind.NoDraft => T("Not enough scan data to import this game. Rescan.", "Недостаточно данных поиска. Обновите поиск.", "Недостатньо даних пошуку. Оновіть пошук."),
        ImportRejectionKind.UnreadableMancpn => T("Metadata file changed after scanning and can't be read. Rescan.", "Служебный файл изменился после поиска и не читается. Обновите поиск.", "Службовий файл змінився після пошуку й не читається. Оновіть пошук."),
        ImportRejectionKind.ManifestMissing => T("Game manifest in .egstore is missing or unreadable. Rescan.", "Манифест игры в .egstore исчез или не читается. Обновите поиск.", "Маніфест гри в .egstore зник або не читається. Оновіть пошук."),
        ImportRejectionKind.ManifestChanged => T("Game manifest changed after scanning (e.g. game updated). Rescan.", "Манифест игры изменился после поиска (возможно, игра обновилась). Обновите поиск.", "Маніфест гри змінився після пошуку (можливо, гра оновилася). Оновіть пошук."),
        ImportRejectionKind.TargetEntryExists => T("Launcher already has an entry with this installation ID. Rescan.", "В лаунчере уже есть запись с таким ID установки. Обновите поиск.", "У лаунчері вже є запис із таким ID встановлення. Оновіть пошук."),
        ImportRejectionKind.ForeignMancpn => T("Metadata file points to a different game and won't be overwritten.", "Служебный файл указывает на другую игру и не перезаписывается.", "Службовий файл вказує на іншу гру і не перезаписується."),
        ImportRejectionKind.InvalidIdentifier => T("Game metadata contains unsafe identifiers and can't be written.", "Метаданные содержат некорректные идентификаторы и не могут быть записаны.", "Метадані містять небезпечні ідентифікатори, тому їх не можна записати."),
        ImportRejectionKind.ReparsePoint => T("Game folder or .egstore is a symlink/junction. Add the real folder instead.", "Папка игры или .egstore является ссылкой (junction/symlink). Добавьте реальную папку.", "Тека гри або .egstore є посиланням (junction/symlink). Додайте реальну теку."),
        ImportRejectionKind.NotWritable => T("Can't write to the game's .egstore folder. Check drive permissions.", "Нет прав на запись в папку .egstore. Проверьте права доступа и диск.", "Немає прав на запис у теку .egstore. Перевірте права доступу та диск."),
        ImportRejectionKind.TargetEntryUnreadable => T("Launcher has a damaged entry with this ID. Check unfinished imports.", "В лаунчере повреждённая запись с этим ID. Проверьте незавершённые импорты.", "У лаунчері пошкоджений запис із цим ID. Перевірте незавершені імпорти."),
        _ => kind.ToString(),
    };

    /// <param name="backupsToKeep">How many backups of the latest imports the program keeps.</param>
    public static string ImportBackupNote(int backupsToKeep) => _currentLanguage switch
    {
        AppLanguage.Ru => backupsToKeep == 1
            ? "Перед записью сохраняется бэкап (хранится последний импорт) — действие можно будет отменить в Истории."
            : $"Перед записью сохраняется бэкап (хранятся последние {FormatCount(backupsToKeep)}) — импорт можно отменить в Истории.",
        AppLanguage.Uk => backupsToKeep == 1
            ? "Перед записом створюється бекап (зберігається останній імпорт) — дію можна буде скасувати в Історії."
            : $"Перед записом створюється бекап (зберігаються останні {FormatCount(backupsToKeep)}) — імпорт можна скасувати в Історії.",
        _ => backupsToKeep == 1
            ? "A backup is saved before writing (keeps the latest import only), so you can undo it from History."
            : $"A backup is saved before writing (keeps the latest {FormatCount(backupsToKeep)} imports), so you can undo it from History.",
    };

    public static string ImportKeepLauncherClosedNote => T(
        "Keep Epic Games Launcher closed until the import finishes.",
        "Не открывайте Epic Games Launcher до завершения импорта.",
        "Не відкривайте Epic Games Launcher до завершення імпорту.");

    public static string ImportNoInterruptNote => T(
        "Import takes a few seconds and can't be stopped halfway.",
        "Импорт занимает пару секунд и не может быть прерван на середине.",
        "Імпорт триває кілька секунд — перервати його посередині не можна.");

    public static string ImportConfirmButton => T("Confirm import", "Подтвердить импорт", "Підтвердити імпорт");

    public static string NothingToImportTitle => T("Nothing to import", "Нечего импортировать", "Немає чого імпортувати");

    public static string NothingToImportText => T(
        "None of the selected games passed pre-checks. Nothing will be changed; see reasons below.",
        "Ни одна из выбранных игр не прошла проверку. Ничего не изменено; причины ниже.",
        "Жодна з вибраних ігор не пройшла перевірку. Нічого не змінено; причини нижче.");

    // ---------------------------------------------------------------- Import: progress

    public static string ImportRunningTitle => T("Importing…", "Импортируем…", "Імпортуємо…");

    public static string ImportRunningNote => T(
        "Please wait and don't close the window until this finishes.",
        "Подождите и не закрывайте окно до завершения.",
        "Зачекайте й не закривайте вікно до завершення.");

    public static string ImportStarting => T("Starting import…", "Запускаем импорт…", "Запускаємо імпорт…");

    /// <summary>The stage in plain words, without the game.</summary>
    public static string ImportPhaseText(ImportPhase phase) => phase switch
    {
        ImportPhase.Checking => T("Running final checks…", "Финальная проверка…", "Фінальна перевірка…"),
        ImportPhase.CreatingBackup => T("Creating backup…", "Создаём бэкап…", "Створюємо бекап…"),
        ImportPhase.RecyclingTempFiles => T("Cleaning old temporary files…", "Убираем старые временные файлы…", "Прибираємо старі тимчасові файли…"),
        ImportPhase.WritingGame => T("Registering game…", "Добавляем игру…", "Додаємо гру…"),
        ImportPhase.UndoingGame => T("Error occurred; undoing partial game changes…", "Ошибка — откатываем незавершённые изменения…", "Помилка — скасовуємо незавершені зміни…"),
        ImportPhase.Finishing => T("Saving import record…", "Сохраняем запись в историю…", "Записуємо імпорт до історії…"),
        ImportPhase.RotatingBackups => T("Moving old backups to Recycle Bin…", "Отправляем старые бэкапы в Корзину…", "Переміщуємо старі бекапи до Кошика…"),
        _ => phase.ToString(),
    };

    /// <summary>A write step of one game, in plain words (lower case, used inside a sentence).</summary>
    public static string ImportStepText(ImportStep step) => step switch
    {
        ImportStep.RecycleUnreadableMancpn => T("moving damaged game-name file to Recycle Bin", "отправка повреждённого служебного файла в Корзину", "переміщення пошкодженого службового файлу до Кошика"),
        ImportStep.WriteMancpnTemp => T("writing game-name file", "запись служебного файла игры", "запис службового файлу гри"),
        ImportStep.RenameMancpn => T("saving game-name file", "сохранение служебного файла игры", "збереження службового файлу гри"),
        ImportStep.WriteEgiTemp => T("writing launcher entry", "запись карточки в лаунчер", "додавання запису до лаунчера"),
        ImportStep.RecycleReplacedEntry => T("moving replaced launcher entry to Recycle Bin", "перенос старой записи в Корзину", "переміщення старого запису до Кошика"),
        ImportStep.RenameEgi => T("saving launcher entry", "сохранение записи лаунчера", "збереження запису лаунчера"),
        ImportStep.WriteRevisionTemp => T("preparing launcher change counter", "подготовка счётчика изменений", "підготовка лічильника змін"),
        ImportStep.ReplaceRevision => T("updating launcher change counter", "обновление счётчика изменений", "оновлення лічильника змін"),
        ImportStep.Verify => T("verifying written files", "проверка записанных данных", "перевірка записаних даних"),
        ImportStep.RecordResult => T("recording result", "запись результата в журнал", "запис результату в журнал"),
        _ => step.ToString(),
    };

    public static string ImportProgressText(ImportProgress progress)
    {
        var name = GameName(progress.Title, progress.Directory);
        var counter = _currentLanguage switch
        {
            AppLanguage.Ru => $"{FormatCount(progress.GameNumber)} из {FormatCount(progress.GameCount)}",
            AppLanguage.Uk => $"{FormatCount(progress.GameNumber)} з {FormatCount(progress.GameCount)}",
            _ => $"{FormatCount(progress.GameNumber)} of {FormatCount(progress.GameCount)}",
        };
        return progress.Phase switch
        {
            ImportPhase.WritingGame when progress.Step is { } step => _currentLanguage switch
            {
                AppLanguage.Ru => $"Добавляем {name} ({counter}): {ImportStepText(step)}…",
                AppLanguage.Uk => $"Додаємо {name} ({counter}): {ImportStepText(step)}…",
                _ => $"Adding {name} ({counter}): {ImportStepText(step)}…",
            },
            ImportPhase.WritingGame => _currentLanguage switch
            {
                AppLanguage.Ru => $"Добавляем {name} ({counter}): финальная проверка…",
                AppLanguage.Uk => $"Додаємо {name} ({counter}): фінальна перевірка…",
                _ => $"Adding {name} ({counter}): final checks…",
            },
            ImportPhase.UndoingGame => _currentLanguage switch
            {
                AppLanguage.Ru => $"Ошибка с {name} ({counter}); откатываем изменения…",
                AppLanguage.Uk => $"Помилка під час додавання {name} ({counter}); скасовуємо зміни…",
                _ => $"Problem with {name} ({counter}); undoing changes…",
            },
            _ => ImportPhaseText(progress.Phase),
        };
    }

    /// <summary>A note for stages that move files to the Recycle Bin; null otherwise.</summary>
    public static string? ImportProgressNote(ImportProgress progress) =>
        progress.Phase is ImportPhase.RecyclingTempFiles or ImportPhase.UndoingGame or ImportPhase.RotatingBackups
        || progress.Step is ImportStep.RecycleUnreadableMancpn or ImportStep.RecycleReplacedEntry
            ? RecycleBinMayTakeTime
            : null;

    // ---------------------------------------------------------------- Import: result

    public static string ImportOutcomeTitle(ImportOutcome outcome) => outcome switch
    {
        ImportOutcome.Completed => T("Import finished", "Импорт завершён", "Імпорт завершено"),
        ImportOutcome.Failed => T("Import stopped due to an error", "Импорт остановлен из-за ошибки", "Імпорт зупинено через помилку"),
        ImportOutcome.Refused => T("Import didn't start", "Импорт не запущен", "Імпорт не запущено"),
        ImportOutcome.NothingToImport => T("Nothing was imported", "Ничего не импортировано", "Нічого не імпортовано"),
        _ => outcome.ToString(),
    };

    /// <param name="canUndo">The import changed something and can be undone.</param>
    /// <param name="anyImported">At least one game was added before the import stopped.</param>
    public static string ImportOutcomeText(ImportOutcome outcome, bool canUndo, bool anyImported = true) => outcome switch
    {
        ImportOutcome.Completed => T(
            "Games were registered. Open Epic Games Launcher to see them installed.",
            "Игры добавлены. Откройте Epic Games Launcher — они появятся как установленные.",
            "Ігри додано. Відкрийте Epic Games Launcher — вони з’являться як встановлені."),
        ImportOutcome.Failed when canUndo && anyImported => T(
            "A game failed to import, so remaining games were skipped. Earlier games stay added; you can undo the whole import below.",
            "На одной из игр произошла ошибка, остальные пропущены. Уже добавленные игры сохранены; весь импорт можно отменить кнопкой ниже.",
            "Під час імпорту однієї з ігор сталася помилка, решту пропущено. Уже додані ігри збережено; увесь імпорт можна скасувати кнопкою нижче."),
        ImportOutcome.Failed when canUndo => T(
            "Import failed and no game was added. Some partial changes couldn't be reverted automatically; use Undo below to clean them up.",
            "Импорт остановился, игры не добавлены. Часть промежуточных изменений не откатилась автоматически — нажмите «Отменить этот импорт» ниже.",
            "Імпорт зупинився, ігри не додано. Частину проміжних змін не вдалося відкотити автоматично — натисніть «Скасувати цей імпорт» нижче."),
        ImportOutcome.Failed => T(
            "Import failed and no game was added. Partial changes were reverted, so the launcher list is untouched.",
            "Импорт остановился, игры не добавлены. Промежуточные изменения откатились, список лаунчера остался прежним.",
            "Імпорт зупинився, ігри не додано. Проміжні зміни скасовано, список лаунчера залишився без змін."),
        ImportOutcome.Refused => T(
            "A pre-write check stopped the import. Nothing was changed; see reason below.",
            "Проверка перед записью остановила импорт. Ничего не изменено; причина ниже.",
            "Перевірка перед записом зупинила імпорт. Нічого не змінено; причина нижче."),
        ImportOutcome.NothingToImport => T(
            "None of the selected games passed final checks. Nothing was changed.",
            "Ни одна из выбранных игр не прошла финальную проверку. Ничего не изменено.",
            "Жодна з вибраних ігор не пройшла фінальну перевірку. Нічого не змінено."),
        _ => outcome.ToString(),
    };

    public static NotificationSeverity ImportOutcomeSeverity(ImportOutcome outcome) => outcome switch
    {
        ImportOutcome.Completed => NotificationSeverity.Success,
        ImportOutcome.Failed => NotificationSeverity.Error,
        _ => NotificationSeverity.Warning,
    };

    public static string ImportRefusalText(ImportRefusalKind kind) => kind switch
    {
        ImportRefusalKind.LauncherRunning => T("Epic Games Launcher is running. Close it and try again.", "Epic Games Launcher запущен. Закройте его и повторите импорт.", "Epic Games Launcher запущено. Закрийте його й повторіть імпорт."),
        ImportRefusalKind.RegistryChanged => T("The launcher's installed list changed after scanning. Rescan and import again.", "Список игр лаунчера изменился после поиска. Обновите поиск и повторите.", "Список ігор лаунчера змінився після пошуку. Оновіть пошук і повторіть."),
        ImportRefusalKind.NotWritable => T("Can't write to the launcher list or backup folder. Check free space and permissions.", "Нет доступа на запись в папку лаунчера или бэкапов. Проверьте место и права.", "Немає доступу на запис до теки лаунчера або бекапів. Перевірте місце та права."),
        ImportRefusalKind.BackupFailed => T("Couldn't create or verify the backup. Check free disk space and try again.", "Не удалось создать бэкап. Проверьте свободное место на диске.", "Не вдалося створити бекап. Перевірте вільне місце на диску."),
        ImportRefusalKind.TempCleanupFailed => T("Couldn't move old temporary files to Recycle Bin. See technical details.", "Не удалось убрать старые временные файлы в Корзину. См. технические детали.", "Не вдалося перемістити старі тимчасові файли до Кошика. Див. технічні подробиці."),
        ImportRefusalKind.OperationInProgress => T("Another import or undo is already running. Wait until it finishes.", "Уже выполняется другой импорт или отмена. Подождите завершения.", "Уже виконується інший імпорт або скасування. Зачекайте завершення."),
        ImportRefusalKind.IncompleteImportPending => T("An earlier import didn't finish. Recover it first.", "Предыдущий импорт не завершился. Сначала восстановите его.", "Попередній імпорт не завершився. Спочатку відновіть його."),
        ImportRefusalKind.JournalWriteFailed => T("Couldn't write the import journal. Check free disk space and try again.", "Не удалось записать журнал импорта. Проверьте свободное место на диске.", "Не вдалося записати журнал імпорту. Перевірте вільне місце на диску."),
        ImportRefusalKind.PossiblyInterruptedImport => T("Found a backup with an unreadable record. Check it above first.", "Найден бэкап с нечитаемым журналом. Сначала проверьте его выше.", "Знайдено бекап, журнал якого не читається. Спочатку перевірте його вище."),
        ImportRefusalKind.LockUnavailable => T("Couldn't lock the operation. Close other windows of this app and try again.", "Не удалось получить блокировку. Закройте другие копии программы и повторите.", "Не вдалося отримати блокування. Закрийте інші вікна програми та повторіть."),
        _ => kind.ToString(),
    };

    public static string GameImportStatusLabel(GameImportStatus status) => status switch
    {
        GameImportStatus.Imported => T("Added to launcher", "Добавлена в лаунчер", "Додано до лаунчера"),
        GameImportStatus.Failed => T("Not added", "Ошибка добавления", "Не додано"),
        GameImportStatus.NotStarted => T("Not started", "Не начато", "Не розпочато"),
        GameImportStatus.Rejected => T("Skipped", "Пропущена", "Пропущено"),
        _ => status.ToString(),
    };

    public static string GameImportedText => T(
        "Registered as installed. Game files weren't modified.",
        "Игра зарегистрирована как установленная. Файлы игры не изменялись.",
        "Гру зареєстровано як встановлену. Файли гри не змінювалися.");

    /// <summary>A failed game: where it stopped and what became of its changes.</summary>
    public static string GameFailedText(ImportStep? step, bool fullyUndone)
    {
        var where = step is { } s
            ? T($"Stopped while {ImportStepText(s)}.", $"Остановилось на шаге: {ImportStepText(s)}.", $"Зупинилося на кроці: {ImportStepText(s)}.")
            : T("A check right before writing failed.", "Проверка перед записью не пройдена.", "Перевірка перед записом не пройдена.");
        return where + " " + (fullyUndone
            ? T("Its changes were reverted.", "Изменения для этой игры откатились.", "Зміни для цієї гри скасовано.")
            : T(
                $"Some changes couldn't be reverted automatically. Click \"{UndoThisImportButton}\" below.",
                $"Часть изменений не удалось откатить автоматически. Нажмите «{UndoThisImportButton}» ниже.",
                $"Частину змін не вдалося відкотити автоматично. Натисніть «{UndoThisImportButton}» нижче."));
    }

    public static string GameNotStartedText(ImportOutcome outcome) => outcome == ImportOutcome.Refused
        ? T("Nothing written: the import didn't start.", "Ничего не записано: импорт не запустился.", "Нічого не записано: імпорт не запустився.")
        : T("Nothing written: stopped on an earlier game. You can import this one later.", "Ничего не записано: импорт остановился раньше. Можно импортировать позже.", "Нічого не записано: імпорт зупинився раніше. Можна імпортувати пізніше.");

    public static string ImportUnexpectedTitle => T("Unexpected error during import", "Сбой во время импорта", "Збій під час імпорту");

    public static string ImportUnexpectedText => T(
        "An unexpected error happened while importing. Refreshing state now; if anything stayed unfinished, recovery will appear at the top.",
        "Произошла непредвиденная ошибка. Перепроверяем состояние — если импорт остался незавершённым, сверху появится кнопка восстановления.",
        "Сталася неочікувана помилка. Перевіряємо стан — якщо імпорт залишився незавершеним, угорі з’явиться кнопка відновлення.");

    public static string LauncherStartHint => T(
        "Start Epic Games Launcher to see the added games. If a game doesn't launch right away, quit the launcher completely from the icon next to the clock and reopen it.",
        "Откройте Epic Games Launcher, чтобы увидеть добавленные игры. Если игра не запускается сразу, полностью закройте лаунчер через значок рядом с часами и откройте снова.",
        "Відкрийте Epic Games Launcher, щоб побачити додані ігри. Якщо гра не запускається одразу, повністю закрийте лаунчер через значок біля годинника й відкрийте знову.");

    public static string LeftoversTitle => T("Old folders left over", "Остались старые папки", "Залишилися старі теки");

    public static string LeftoversText => T(
        "The launcher no longer uses these old copies, but they still take up disk space. You can move them to the Recycle Bin now or later from History.",
        "Лаунчер больше не использует эти старые копии, но они занимают место на диске. Их можно отправить в Корзину сейчас или позже из Истории.",
        "Лаунчер більше не використовує ці старі копії, але вони займають місце на диску. Їх можна перемістити до Кошика зараз або пізніше з Історії.");

    public static string LeftoverText(string path, int fileCount, long totalBytes, bool isLowerBound)
    {
        var atLeast = isLowerBound ? T("at least ", "минимум ", "щонайменше ") : string.Empty;
        var files = Plural(fileCount, "file", "files", "файл", "файла", "файлов", "файл", "файли", "файлів");
        return $"{path}: {atLeast}{files}, {atLeast}{FormatSize(totalBytes)}";
    }

    public static string UndoThisImportButton => T("Undo this import", "Отменить этот импорт", "Скасувати цей імпорт");

    public static string UndoThisImportText => T(
        "You can undo this import: games leave the launcher list while your game files stay untouched.",
        "Этот импорт можно отменить: игры исчезнут из списка лаунчера, а файлы на диске останутся на месте.",
        "Цей імпорт можна скасувати: ігри зникнуть зі списку лаунчера, а файли на диску залишаться на місці.");

    // ---------------------------------------------------------------- Rollback (undo of an import)

    public static string RollbackCheckingTitle => T("Checking undo plan…", "Проверяем отмену…", "Перевіряємо план скасування…");

    public static string RollbackCheckingText => T(
        "Comparing backup with the current launcher list. Nothing is changed yet.",
        "Сверяем бэкап с текущим списком лаунчера. Пока ничего не меняется.",
        "Звіряємо бекап із поточним списком лаунчера. Поки нічого не змінюється.");

    public static string RollbackRefusedTitle => T("Can't undo right now", "Сейчас отменить нельзя", "Зараз скасувати не можна");

    public static string RollbackRefusalText(RollbackRefusalKind kind) => kind switch
    {
        RollbackRefusalKind.InvalidBackupId => T("This history item isn't a valid backup.", "Эта запись не является бэкапом программы.", "Цей запис не є бекапом програми."),
        RollbackRefusalKind.BackupNotFound => T("The backup for this import no longer exists.", "Бэкап этого импорта уже удалён.", "Бекап цього імпорту вже видалено."),
        RollbackRefusalKind.JournalInvalid => T("Can't read this import's journal record.", "Журнал этого импорта повреждён и не читается.", "Журнал цього імпорту пошкоджений і не читається."),
        RollbackRefusalKind.BackupCorrupt => T("The backup is damaged and doesn't match its checksum. Nothing was changed.", "Бэкап повреждён. Для безопасности ничего не изменено.", "Бекап пошкоджено. Задля безпеки нічого не змінено."),
        RollbackRefusalKind.RegistryMismatch => T("This import belongs to a different launcher installation.", "Этот импорт делался для другой установки лаунчера.", "Цей імпорт виконувався для іншого встановлення лаунчера."),
        RollbackRefusalKind.RegistryUnavailable => T("Can't read the launcher's installed games list right now.", "Не удаётся прочитать список установленных игр лаунчера.", "Не вдається прочитати список встановлених ігор лаунчера."),
        RollbackRefusalKind.LauncherRunning => T("Epic Games Launcher is running. Close it first, then try again.", "Epic Games Launcher запущен. Закройте его и повторите попытку.", "Epic Games Launcher запущено. Закрийте його й повторіть спробу."),
        RollbackRefusalKind.OperationInProgress => T("Another import or undo is already running. Wait until it finishes.", "Уже выполняется другая операция. Подождите завершения.", "Уже виконується інша операція. Зачекайте завершення."),
        RollbackRefusalKind.SnapshotFailed => T("Couldn't save a safety snapshot before undoing. Check free disk space.", "Не удалось сохранить снимок перед отменой. Проверьте место на диске.", "Не вдалося зберегти знімок перед скасуванням. Перевірте місце на диску."),
        RollbackRefusalKind.RegistryChanged => T("The launcher list changed while preparing the undo. Make sure the launcher is closed and retry.", "Список игр изменился во время подготовки отмены. Убедитесь, что лаунчер закрыт, и повторите.", "Список ігор змінився під час підготовки скасування. Переконайтеся, що лаунчер закрито, і повторіть."),
        RollbackRefusalKind.NotIncomplete => T("This import finished normally.", "Этот импорт завершился штатно.", "Цей імпорт завершився нормально."),
        RollbackRefusalKind.LockUnavailable => T("Couldn't lock the operation. Close other windows of this app and retry.", "Не удалось получить блокировку. Закройте другие окна программы и повторите.", "Не вдалося отримати блокування. Закрийте інші вікна програми та повторіть."),
        RollbackRefusalKind.RevisionRepairImpossible => T("The launcher's change counter is damaged beyond automatic repair. See technical details.", "Счётчик изменений лаунчера повреждён и не может быть восстановлен автоматически. См. технические детали.", "Лічильник змін лаунчера пошкоджений — відновити його автоматично не вдасться. Див. технічні подробиці."),
        RollbackRefusalKind.AlreadyInLauncher => T(
            "Epic Games Launcher has already added the games from this import, and the program doesn't undo that. Removing a game in the launcher would also delete its files.",
            "Epic Games Launcher уже добавил игры из этого импорта, а программа такое не отменяет. Если удалить игру в лаунчере, он сотрёт и её файлы.",
            "Epic Games Launcher уже додав ігри з цього імпорту, а програма такого не скасовує. Якщо видалити гру в лаунчері, він зітре і її файли."),
        _ => kind.ToString(),
    };

    public static string RollbackConfirmTitle(string timeText) => T($"Undo import from {timeText}?", $"Отменить импорт от {timeText}?", $"Скасувати імпорт від {timeText}?");

    public static string RollbackConfirmText => T(
        "These games will be removed from the launcher list (the games' own files stay untouched on disk). The small game-name file added inside .egstore moves to the Recycle Bin, replaced entries are restored where safe, and a safety copy is saved first. You can import the games again later.",
        "Игры уберутся из списка установленных в лаунчере, а их файлы на диске останутся нетронутыми. Служебный файл в .egstore уйдёт в Корзину, заменённые старые записи вернутся на место, если это безопасно, а сначала сохранится снимок. Игры можно будет импортировать снова.",
        "Ігри буде прибрано зі списку встановлених у лаунчері, а їхні файли на диску залишаться недоторканими. Службовий файл у .egstore буде переміщено до Кошика, замінені старі записи повернуться на місце, якщо це безпечно; перед цим буде збережено знімок. Ігри можна буде імпортувати знову.");

    public static string RollbackKeepLauncherClosedNote => T(
        "Keep Epic Games Launcher closed until the undo finishes. It can't be stopped halfway.",
        "Не открывайте Epic Games Launcher до завершения отмены. Остановить её на середине нельзя.",
        "Не відкривайте Epic Games Launcher до завершення скасування. Зупинити його посередині не можна.");

    public static string RollbackRevisionRepairNote => T(
        "The launcher's damaged change counter will also be repaired.",
        "Повреждённый счётчик изменений лаунчера также будет восстановлен.",
        "Пошкоджений лічильник змін лаунчера також буде відновлено.");

    public static string RollbackConfirmButton => T("Undo import", "Отменить импорт", "Скасувати імпорт");

    public static string NothingToUndoTitle => T("Nothing left to undo", "Отменять нечего", "Немає чого скасовувати");

    public static string NothingToUndoText => T(
        "Everything from this import was already undone or changed later. Nothing will be modified.",
        "Все изменения этого импорта уже отменены или перезаписаны позже. Ничего не изменится.",
        "Усі зміни цього імпорту вже скасовано або перезаписано пізніше. Нічого не зміниться.");

    public static string RollbackActionText(RollbackActionKind kind) => kind switch
    {
        RollbackActionKind.RecycleEntry => T("Remove game from launcher list (move entry to Recycle Bin)", "Убрать игру из списка лаунчера (запись уйдёт в Корзину)", "Прибрати гру зі списку лаунчера (запис буде переміщено до Кошика)"),
        RollbackActionKind.RecycleMancpn => T("Move created game-name file to Recycle Bin", "Отправить созданный служебный файл игры в Корзину", "Перемістити створений службовий файл гри до Кошика"),
        RollbackActionKind.RestoreReplacedEntry => T("Restore replaced old launcher entry", "Восстановить заменённую старую запись лаунчера", "Відновити замінений старий запис лаунчера"),
        RollbackActionKind.RecycleTempFile => T("Move leftover temp file to Recycle Bin", "Отправить временный файл в Корзину", "Перемістити тимчасовий файл до Кошика"),
        RollbackActionKind.SkipGame => T("Leave game as is", "Оставить игру как есть", "Залишити гру як є"),
        _ => kind.ToString(),
    };

    public static string RollbackActionStatusText(RollbackActionStatus status) => status switch
    {
        RollbackActionStatus.Planned => T("Will be done", "Запланировано", "Заплановано"),
        RollbackActionStatus.Done => T("Completed", "Выполнено", "Виконано"),
        RollbackActionStatus.Skipped => T("Not done (skipped; see technical details)", "Пропущено (см. технические детали)", "Пропущено (див. технічні подробиці)"),
        RollbackActionStatus.Failed => T("Couldn't be done", "Не удалось выполнить", "Не вдалося виконати"),
        _ => status.ToString(),
    };

    /// <summary>Calm status when leaving a game untouched intentionally.</summary>
    public static string RollbackActionStatusText(RollbackActionKind kind, RollbackActionStatus status) =>
        kind == RollbackActionKind.SkipGame && status == RollbackActionStatus.Skipped
            ? GameLeftAsItIsStatus
            : RollbackActionStatusText(status);

    public static string GameLeftAsItIsStatus => T(
        "Left unchanged (see technical details for why).",
        "Оставлено без изменений (причина в технических деталях).",
        "Залишено без змін (причина в технічних подробицях).");

    /// <summary>One line for a game of an undo: what happens or happened to it as a whole.</summary>
    public static string RollbackGameSummary(IReadOnlyCollection<RollbackActionStatus> statuses, bool isPlan)
    {
        if (statuses.Any(s => s == RollbackActionStatus.Failed))
        {
            return T("Partly undone", "Отменено частично", "Скасовано частково");
        }

        if (statuses.Any(s => s == RollbackActionStatus.Planned))
        {
            return T("Will be undone", "Будет отменено", "Буде скасовано");
        }

        if (statuses.Any(s => s == RollbackActionStatus.Done))
        {
            return T("Undone", "Отменено", "Скасовано");
        }

        return isPlan
            ? T("Nothing to change", "Изменений не требуется", "Змін не потрібно")
            : T("Left as is", "Оставлено как есть", "Залишено як є");
    }

    public static string RollbackRunningTitle => T("Undoing import…", "Отменяем импорт…", "Скасовуємо імпорт…");

    public static string RollbackRunningNote => T(
        "Please wait and don't close the window until this finishes.",
        "Подождите и не закрывайте окно до завершения.",
        "Зачекайте й не закривайте вікно до завершення.");

    public static string RollbackStarting => T("Starting undo…", "Запускаем отмену…", "Запускаємо скасування…");

    public static string RollbackPhaseText(RollbackPhase phase) => phase switch
    {
        RollbackPhase.Checking => T("Checking backup and launcher list…", "Сверяем бэкап и список лаунчера…", "Звіряємо бекап і список лаунчера…"),
        RollbackPhase.CopyingRegistry => T("Saving safety copy…", "Сохраняем текущее состояние…", "Зберігаємо поточний стан…"),
        RollbackPhase.UndoingGame => T("Undoing game…", "Отменяем игру…", "Скасовуємо зміни для гри…"),
        RollbackPhase.UpdatingRevision => T("Updating change counter…", "Обновляем счётчик изменений…", "Оновлюємо лічильник змін…"),
        RollbackPhase.Finishing => T("Saving undo record…", "Сохраняем запись об отмене…", "Зберігаємо запис про скасування…"),
        _ => phase.ToString(),
    };

    public static string RollbackProgressText(RollbackProgress progress, LauncherKind launcher = LauncherKind.Eosh)
    {
        if (progress.Phase != RollbackPhase.UndoingGame)
        {
            return RollbackPhaseText(progress.Phase);
        }

        var counter = _currentLanguage switch
        {
            AppLanguage.Ru => $"{FormatCount(progress.GameNumber)} из {FormatCount(progress.GameCount)}",
            AppLanguage.Uk => $"{FormatCount(progress.GameNumber)} з {FormatCount(progress.GameCount)}",
            _ => $"{FormatCount(progress.GameNumber)} of {FormatCount(progress.GameCount)}",
        };
        var text = _currentLanguage switch
        {
            AppLanguage.Ru => $"Отмена {GameName(progress.Title, progress.Directory)} ({counter})",
            AppLanguage.Uk => $"Скасування {GameName(progress.Title, progress.Directory)} ({counter})",
            _ => $"Undoing {GameName(progress.Title, progress.Directory)} ({counter})",
        };
        return progress.Action is { } action
            ? text + ": " + LowerFirst(RollbackActionText(action, launcher)) + "…"
            : text + "…";
    }

    /// <summary>A note for actions that move files to the Recycle Bin; null otherwise.</summary>
    public static string? RollbackProgressNote(RollbackProgress progress) =>
        progress.Action is RollbackActionKind.RecycleEntry or RollbackActionKind.RecycleMancpn or RollbackActionKind.RecycleTempFile
            ? RecycleBinMayTakeTime
            : null;

    public static string RollbackOutcomeTitle(RollbackOutcome outcome) => outcome switch
    {
        RollbackOutcome.Completed => T("Import undone", "Импорт отменён", "Імпорт скасовано"),
        RollbackOutcome.Failed => T("Partly undone", "Импорт отменён частично", "Імпорт скасовано частково"),
        RollbackOutcome.Refused => T("Nothing was undone", "Отмена не выполнена", "Скасування не виконано"),
        RollbackOutcome.DryRun => T("Nothing changed yet", "Пока ничего не изменено", "Поки нічого не змінено"),
        _ => outcome.ToString(),
    };

    public static string RollbackOutcomeText(RollbackOutcome outcome) => outcome switch
    {
        RollbackOutcome.Completed => T(
            "The games were removed from the launcher list; their files on disk stayed untouched.",
            "Игры убраны из списка лаунчера; их файлы на диске остались нетронутыми.",
            "Ігри прибрано зі списку лаунчера; їхні файли на диску залишилися недоторканими."),
        RollbackOutcome.Failed => T(
            "Some steps failed (see list below). Fix the blocker and run Undo again to finish remaining items.",
            "Часть шагов не выполнилась (см. список ниже). Устраните причину и повторите отмену.",
            "Частина кроків не виконалася (див. список нижче). Усуньте причину й повторіть скасування."),
        RollbackOutcome.Refused => T(
            "A final check stopped the undo. Launcher list wasn't changed.",
            "Финальная проверка остановила отмену. Список лаунчера не изменился.",
            "Фінальна перевірка зупинила скасування. Список лаунчера не змінився."),
        RollbackOutcome.DryRun => T("Only checked; nothing was changed.", "Выполнена только проверка; ничего не изменено.", "Виконано лише перевірку; нічого не змінено."),
        _ => outcome.ToString(),
    };

    public static NotificationSeverity RollbackOutcomeSeverity(RollbackOutcome outcome) => outcome switch
    {
        RollbackOutcome.Completed => NotificationSeverity.Success,
        RollbackOutcome.Failed => NotificationSeverity.Error,
        RollbackOutcome.Refused => NotificationSeverity.Warning,
        _ => NotificationSeverity.Info,
    };

    public static string RollbackUnexpectedTitle => T("Unexpected error during undo", "Сбой во время отмены", "Збій під час скасування");

    public static string RollbackUnexpectedText => T(
        "An unexpected error occurred while undoing. Refreshing game list and history now.",
        "Во время отмены произошла ошибка. Обновляем список игр и историю.",
        "Під час скасування сталася помилка. Оновлюємо список ігор та історію.");

    public static string RollbackCheckUnexpectedText => T(
        "An unexpected error happened while checking undo plan. Nothing was changed.",
        "При проверке отмены произошла ошибка. Ничего не изменено.",
        "Під час перевірки плану скасування сталася помилка. Нічого не змінено.");

    // ---------------------------------------------------------------- Import history

    public static string HistoryTitle => T("History", "История", "Історія");

    public static string HistoryEmptyText => T("No imports yet.", "Импортов пока не было.", "Імпортів ще не було.");

    public static string HistoryItemTitle(string timeText) => T($"Import · {timeText}", $"Импорт · {timeText}", $"Імпорт · {timeText}");

    public static string JournalOutcomeText(JournalOutcome outcome) => outcome switch
    {
        JournalOutcome.BackingUp => T("Interrupted during backup", "Прерван на создании бэкапа", "Перервано під час створення бекапу"),
        JournalOutcome.BackupFailed => T("Backup failed (nothing changed)", "Ошибка бэкапа (ничего не изменено)", "Помилка бекапу (нічого не змінено)"),
        JournalOutcome.Applying => T("Interrupted while adding games", "Прерван во время добавления игр", "Перервано під час додавання ігор"),
        JournalOutcome.Completed => T("Finished", "Завершён", "Завершено"),
        JournalOutcome.Failed => T("Stopped with error", "Остановлен с ошибкой", "Зупинено з помилкою"),
        _ => outcome.ToString(),
    };

    public static string JournalGameStatusText(JournalGameStatus status) => status switch
    {
        JournalGameStatus.Planned => T("Not started", "Не начато", "Не розпочато"),
        JournalGameStatus.Imported => T("Added to launcher", "Добавлена в лаунчер", "Додано до лаунчера"),
        JournalGameStatus.Failed => T("Not added", "Ошибка", "Не додано"),
        JournalGameStatus.NotStarted => T("Not started", "Не начато", "Не розпочато"),
        JournalGameStatus.Applying => T("Interrupted mid-write", "Прервано при записи", "Перервано під час запису"),
        _ => status.ToString(),
    };

    public static string HistoryUndoneText(string timeText) => T($"Undone {timeText}", $"Отменено {timeText}", $"Скасовано {timeText}");

    public static string HistoryUnreadableTitle => T("Unreadable record", "Нечитаемая запись", "Журнал не читається");

    public static string HistoryUnreadableText => T(
        "This import record can't be read, so it can't be undone from here.",
        "Журнал этого импорта не читается, поэтому отменить его отсюда нельзя.",
        "Журнал цього імпорту не читається, тому скасувати його звідси не можна.");

    public static string HistoryInterruptedText => T(
        "This import didn't finish. Use the recovery banner at the top.",
        "Импорт не завершился. Воспользуйтесь кнопкой восстановления вверху окна.",
        "Імпорт не завершився. Скористайтеся кнопкою відновлення вгорі вікна.");

    public static string HistoryGamesSummary(int added, int total, int undone, int failedNeedsUndo = 0)
    {
        if (added == 0)
        {
            return failedNeedsUndo > 0
                ? T("No games added; partial changes need undo.", "Игры не добавлены; остались незавершённые изменения.", "Ігри не додано; залишилися незавершені зміни.")
                : T("No games added.", "Игры не добавлены.", "Ігри не додано.");
        }

        return _currentLanguage switch
        {
            AppLanguage.Ru => $"Добавлено {FormatCount(added)} из {FormatCount(total)}"
                              + (undone > 0 ? $", отменено: {FormatCount(undone)}" : string.Empty)
                              + (failedNeedsUndo > 0 ? "; есть неполные изменения" : string.Empty),
            AppLanguage.Uk => $"Додано {FormatCount(added)} з {FormatCount(total)}"
                              + (undone > 0 ? $", скасовано: {FormatCount(undone)}" : string.Empty)
                              + (failedNeedsUndo > 0 ? "; є неповні зміни" : string.Empty),
            _ => $"{FormatCount(added)} of {FormatCount(total)} added"
                 + (undone > 0 ? $", {FormatCount(undone)} undone" : string.Empty)
                 + (failedNeedsUndo > 0 ? "; partial changes need undo" : string.Empty),
        };
    }

    public static string? HistoryLeftoversText(int total, int cleanedUp)
    {
        if (total == 0)
        {
            return null;
        }

        var folders = Plural(total, "old folder", "old folders", "старая папка", "старые папки", "старых папок", "стара тека", "старі теки", "старих тек");
        return _currentLanguage switch
        {
            AppLanguage.Ru => cleanedUp == 0 ? $"Осталось: {folders} на диске"
                : cleanedUp == total ? $"Старые папки ({FormatCount(total)}) отправлены в Корзину"
                : $"Старые папки: {FormatCount(cleanedUp)} из {FormatCount(total)} в Корзине",
            AppLanguage.Uk => cleanedUp == 0 ? $"Залишилося: {folders} на диску"
                : cleanedUp == total ? $"Старі теки ({FormatCount(total)}) переміщено до Кошика"
                : $"Старі теки: {FormatCount(cleanedUp)} з {FormatCount(total)} у Кошику",
            _ => cleanedUp == 0 ? $"{folders} left on disk"
                : cleanedUp == total ? $"{folders} moved to Recycle Bin"
                : $"{folders}: {FormatCount(cleanedUp)} moved to Recycle Bin",
        };
    }

    public static string UndoButton => T("Undo", "Отменить", "Скасувати");

    public static string UndoLastImportButton => T("Undo last import", "Отменить прошлый импорт", "Скасувати останній імпорт");

    public static string LatestUndoableText(string timeText, int gameCount, int partialChangeCount = 0)
    {
        if (gameCount <= 0)
        {
            return T(
                $"Last undoable: {timeText} (partial changes)",
                $"Можно отменить: {timeText} (неполные изменения)",
                $"Можна скасувати: {timeText} (неповні зміни)");
        }

        var games = Plural(gameCount, "game", "games", "игра", "игры", "игр", "гра", "гри", "ігор");
        return partialChangeCount > 0
            ? T($"Last undoable: {timeText} ({games} + partial)", $"Можно отменить: {timeText} ({games} и неполные изменения)", $"Можна скасувати: {timeText} ({games} і неповні зміни)")
            : T($"Last undoable: {timeText} ({games})", $"Можно отменить: {timeText} ({games})", $"Можна скасувати: {timeText} ({games})");
    }

    public static Notification HistoryLoadFailed(Exception exception) => new(
        NotificationSeverity.Warning,
        T("Couldn't load import history", "Не удалось загрузить историю", "Не вдалося завантажити історію"),
        T(
            "Couldn't read saved import records. Try refreshing History.",
            "Не удалось прочитать записи прошлых импортов. Попробуйте обновить историю.",
            "Не вдалося прочитати записи попередніх імпортів. Спробуйте оновити історію."),
        exception.ToString());

    // ---------------------------------------------------------------- Technical details (labels; values come from the core)

    public static string DetailFailedStep => T("Failed step", "Шаг с ошибкой", "Крок із помилкою");

    public static string DetailCreated => T("Created", "Создано", "Створено");

    public static string DetailRecycled => T("Moved to Recycle Bin", "В Корзине", "У Кошику");

    public static string DetailNotUndone => T("Not undone", "Не отменено", "Не скасовано");

    public static string DetailNote => T("Note", "Заметка", "Нотатка");

    public static string DetailRunningProcess => T("Running", "Запущено", "Запущено");

    public static string DetailError => T("Error", "Ошибка", "Помилка");

    public static string DetailBackup => T("Backup", "Бэкап", "Бекап");

    public static string DetailBackupFolder => T("Backup folder", "Папка бэкапа", "Тека бекапу");

    public static string DetailRecycledTempFile => T("Temp file recycled", "Временный файл в Корзине", "Тимчасовий файл у Кошику");

    public static string DetailUnreadableEntry => T("Unreadable entry (untouched)", "Нечитаемая запись (не тронута)", "Запис не читається (не змінено)");

    public static string DetailUnfinishedImport => T("Unfinished import", "Незавершённый импорт", "Незавершений імпорт");

    public static string DetailBackupWithoutRecord => T("Backup without readable record", "Бэкап без читаемого журнала", "Бекап із пошкодженим журналом");

    public static string DetailPreUndoCopy => T("Pre-undo snapshot", "Снимок до отмены", "Знімок до скасування");

    public static string DetailProcess(EpicProcessInfo process) => ProcessText(process);

    public static string DetailUnexpectedTrialOutcome(RollbackOutcome outcome) =>
        TechnicalLine(T("Unexpected check outcome", "Неожиданный итог проверки", "Несподіваний підсумок перевірки"), outcome.ToString());

    /// <summary>One action of an undo as a technical line: kind, status, file and the core's reason.</summary>
    public static string DetailRollbackAction(RollbackAction action) =>
        TechnicalLine($"{action.Kind} {action.Status}", action.Reason is null ? action.Path : $"{action.Path} - {action.Reason}");

    /// <summary>One game of a backup's record as a technical line.</summary>
    public static string DetailHistoryGame(BackupGameInfo game) =>
        TechnicalLine(game.IsUndone ? $"{game.Status}, undone" : game.Status.ToString(), $"{game.InstallationId} {game.Directory}");

    /// <summary>Joins sentences of a message with a space.</summary>
    public static string Sentences(params string[] sentences) =>
        string.Join(" ", sentences.Where(s => !string.IsNullOrWhiteSpace(s)));

    private static string LowerFirst(string text) =>
        text.Length == 0 ? text : char.ToLower(text[0], Culture) + text[1..];
}
