using EgsLibraryImporter.Core;
using EgsLibraryImporter.Core.Catalog;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Scanning;

namespace EgsLibraryImporter.Presentation.Text;

/// <summary>
/// Texts that depend on the launcher found: the new Epic Games Launcher (it imports <c>.item</c> files when it starts),
/// the launcher with the EOSH registry (the texts of the other files), or none.
/// </summary>
public static partial class UiText
{
    /// <summary>D8: what to do after an import for the new launcher.</summary>
    public static string Eglv2LauncherStartHint => T(
        "Start the launcher (if it's open, quit it from its icon next to the clock and open it again). The games will appear by themselves.",
        "Запустите лаунчер (если открыт — выйдите через значок у часов и откройте снова), игры появятся сами.",
        "Запустіть лаунчер (якщо він відкритий — вийдіть через значок біля годинника й відкрийте знову), ігри з’являться самі.");

    /// <summary>The hint shown after a successful import, for the launcher it was written for.</summary>
    public static string LauncherStartHintFor(LauncherKind launcher) =>
        launcher == LauncherKind.Eglv2 ? Eglv2LauncherStartHint : LauncherStartHint;

    // ---------------------------------------------------------------- Game statuses

    public static string StatusLabel(GameStatus status, MancpnState mancpnState, LauncherKind launcher) =>
        StatusLabel(status, mancpnState);

    public static string StatusExplanation(GameStatus status, MancpnState mancpnState, LauncherKind launcher) => (launcher, status) switch
    {
        (LauncherKind.Eglv2, GameStatus.ConflictBlocked) => T(
            "The launcher already lists this game in another folder. The program never replaces entries of the new launcher.",
            "Лаунчер уже числит эту игру в другой папке. Записи нового лаунчера программа не заменяет.",
            "Лаунчер уже має цю гру в іншій теці. Записи нового лаунчера програма не замінює."),
        _ => StatusExplanation(status, mancpnState),
    };

    public static string StatusAction(GameStatus status, MancpnState mancpnState, LauncherKind launcher) => (launcher, status) switch
    {
        (LauncherKind.Eglv2, GameStatus.Ready) => T(
            "Keep it checked and click Import. The game appears in the launcher after its next start, without downloading again.",
            "Оставьте галочку и нажмите «Импортировать»: игра появится в лаунчере после его следующего запуска, без повторной загрузки.",
            "Залиште позначку й натисніть «Імпортувати»: гра з’явиться в лаунчері після його наступного запуску, без повторного завантаження."),
        (LauncherKind.Eglv2, GameStatus.ConflictBlocked) => T(
            "If the other folder no longer exists, start the launcher and close it: it drops that entry itself. Then search again. If both copies exist, uninstall the other one in the launcher (this deletes its files) and search again.",
            "Если другой папки уже нет, запустите лаунчер и закройте его: он сам уберёт эту запись. Затем повторите поиск. Если есть обе копии, удалите другую через лаунчер (её файлы будут стёрты) и повторите поиск.",
            "Якщо іншої теки вже немає, запустіть лаунчер і закрийте його: він сам прибере цей запис. Потім повторіть пошук. Якщо є обидві копії, видаліть іншу через лаунчер (її файли буде стерто) і повторіть пошук."),
        (LauncherKind.Eglv2, GameStatus.Unidentified) => T(
            "The program can't tell which game this is. Install or repair it through Epic Games Launcher.",
            "Программа не может определить, что это за игра. Установите или восстановите её через Epic Games Launcher.",
            "Програма не може визначити, що це за гра. Встановіть або відновіть її через Epic Games Launcher."),
        _ => StatusAction(status, mancpnState),
    };

    // ---------------------------------------------------------------- Closing the new launcher

    /// <summary>The copy of the launcher's list made before closing it failed: the launcher was not closed.</summary>
    public static Notification LauncherListBackupFailed(string error, string? folder) => new(
        NotificationSeverity.Error,
        T("Launcher not closed", "Лаунчер не закрыт", "Лаунчер не закрито"),
        T(
            "Before closing the launcher, the program saves a copy of its list of installed games to the backup folder. The copy failed, so the launcher was left open. Check that the backup folder is available, or quit the launcher yourself from its icon next to the clock.",
            "Перед закрытием лаунчера программа сохраняет копию его списка установленных игр в папку резервных копий. Копия не получилась, поэтому лаунчер оставлен открытым. Проверьте, доступна ли папка резервных копий, или закройте лаунчер сами через значок у часов.",
            "Перед закриттям лаунчера програма зберігає копію його списку встановлених ігор у теку резервних копій. Копія не вдалася, тому лаунчер залишено відкритим. Перевірте, чи доступна тека резервних копій, або закрийте лаунчер самостійно через значок біля годинника."),
        Lines(folder is null
            ? [TechnicalLine(DetailReason, error)]
            : [TechnicalLine(DetailReason, error), TechnicalLine(LauncherListCopyLabel, folder)]));

    /// <summary>The close outcome with the folder of the list copy added to its details.</summary>
    public static Notification WithLauncherListCopy(Notification outcome, string folder)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        var line = TechnicalLine(LauncherListCopyLabel, folder);
        return outcome with { Details = string.IsNullOrWhiteSpace(outcome.Details) ? line : outcome.Details + Environment.NewLine + line };
    }

    private static string LauncherListCopyLabel => T(
        "Copy of the launcher's list before closing",
        "Копия списка лаунчера перед закрытием",
        "Копія списку лаунчера перед закриттям");

    // ---------------------------------------------------------------- Scan notices

    public static Notification Eglv2ListUnavailableNotice(string listPath, string? error) => new(
        NotificationSeverity.Error,
        T("Can't read launcher installed list", "Не удаётся прочитать список установленных игр", "Не вдається прочитати список встановлених ігор"),
        T(
            "Importing is unavailable until the launcher's list of installed games can be read. Start Epic Games Launcher, close it and search again.",
            "Импорт недоступен, пока не читается список установленных игр лаунчера. Запустите Epic Games Launcher, закройте его и повторите поиск.",
            "Імпорт недоступний, доки не читається список встановлених ігор лаунчера. Запустіть Epic Games Launcher, закрийте його й повторіть пошук."),
        Lines(new[]
        {
            TechnicalLine(T("Installed list file", "Файл списка игр", "Файл списку ігор"), listPath),
            TechnicalLine(DetailReason, error ?? "-"),
        }));

    public static Notification Eglv2UnreadableItemsNotice(IReadOnlyList<string> fileNames) => new(
        NotificationSeverity.Warning,
        T("Some files waiting for the launcher are unreadable", "Часть файлов для лаунчера не читается", "Частина файлів для лаунчера не читається"),
        _currentLanguage switch
        {
            AppLanguage.Ru => $"В папке Manifests лаунчера не читаются файлы: {FormatCount(fileNames.Count)}. Программа их не трогает; остальные игры можно импортировать.",
            AppLanguage.Uk => $"У теці Manifests лаунчера не читаються файли: {FormatCount(fileNames.Count)}. Програма їх не чіпає; решту ігор можна імпортувати.",
            _ => $"{Plural(fileNames.Count, "file", "files", "файл", "файла", "файлов", "файл", "файли", "файлів")} in the launcher's Manifests folder couldn't be read. They are left untouched; other games can still be imported.",
        },
        Lines(fileNames));

    /// <summary>The new launcher keeps no game catalog this program can read: names come from the folders.</summary>
    public static Notification Eglv2CatalogNotice(CatalogState state, string? error, string path) => new(
        NotificationSeverity.Info,
        T("Game names are taken from folders", "Названия игр взяты из папок", "Назви ігор узято з тек"),
        T(
            "The new Epic Games Launcher doesn't keep the game catalog this program used to read, so game names are taken from folder names and add-ons (DLC) aren't detected at all. Whether a game belongs to your account can't be checked here.",
            "Новый Epic Games Launcher не хранит каталог игр, который раньше читала программа, поэтому названия игр взяты из имён папок, а дополнения (DLC) не определяются совсем. Принадлежит ли игра вашему аккаунту, здесь проверить нельзя.",
            "Новий Epic Games Launcher не зберігає каталог ігор, який раніше читала програма, тому назви ігор узято з назв тек, а доповнення (DLC) не визначаються зовсім. Чи є гра на вашому акаунті, тут перевірити не можна."),
        Lines(new[] { TechnicalLine(T("Catalog file", "Файл каталога", "Файл каталогу"), path), TechnicalLine(DetailReason, error ?? state.ToString()) }));

    public static Notification PendingLauncherImportNotice(int count) => new(
        NotificationSeverity.Info,
        T("Games waiting for the launcher", "Игры ждут запуска лаунчера", "Ігри чекають запуску лаунчера"),
        _currentLanguage switch
        {
            AppLanguage.Ru => $"Для лаунчера уже подготовлено игр: {FormatCount(count)}. {Eglv2LauncherStartHint}",
            AppLanguage.Uk => $"Для лаунчера вже підготовлено ігор: {FormatCount(count)}. {Eglv2LauncherStartHint}",
            _ => $"{Plural(count, "game is", "games are", "игра", "игры", "игр", "гра", "гри", "ігор")} already prepared for the launcher. {Eglv2LauncherStartHint}",
        });

    // ---------------------------------------------------------------- Import

    public static string ImportPlanningErrorText(ImportPlanningErrorKind kind, LauncherKind launcher) => (launcher, kind) switch
    {
        (LauncherKind.Eglv2, ImportPlanningErrorKind.RegistryUnavailable) => T(
            "Can't read the launcher's list of installed games. Start Epic Games Launcher, close it and search again.",
            "Не удаётся прочитать список установленных игр лаунчера. Запустите Epic Games Launcher, закройте его и повторите поиск.",
            "Не вдається прочитати список встановлених ігор лаунчера. Запустіть Epic Games Launcher, закрийте його й повторіть пошук."),
        _ => ImportPlanningErrorText(kind),
    };

    public static string UndoThisImportTextFor(LauncherKind launcher) => launcher == LauncherKind.Eglv2
        ? T(
            "You can undo this import until the launcher starts: the prepared files go to the Recycle Bin. Once the launcher has added the games, the program can't undo it.",
            "Этот импорт можно отменить, пока лаунчер не запущен: подготовленные файлы уйдут в Корзину. Когда лаунчер уже добавил игры, программа это не отменяет.",
            "Цей імпорт можна скасувати, доки лаунчер не запущено: підготовлені файли буде переміщено до Кошика. Коли лаунчер уже додав ігри, програма цього не скасовує.")
        : UndoThisImportText;

    // ---------------------------------------------------------------- Undo and recovery

    public static string RollbackConfirmTextFor(LauncherKind launcher) => launcher == LauncherKind.Eglv2
        ? T(
            "The files prepared for the launcher move to the Recycle Bin, so the launcher won't add these games when it starts. The small game-name file added inside .egstore moves there too. The games' own files stay untouched; you can import them again later.",
            "Файлы, подготовленные для лаунчера, уйдут в Корзину, и при запуске он эти игры не добавит. Служебный файл в .egstore тоже уйдёт в Корзину. Файлы самих игр остаются нетронутыми; игры можно будет импортировать снова.",
            "Файли, підготовлені для лаунчера, буде переміщено до Кошика, і під час запуску він ці ігри не додасть. Службовий файл у .egstore теж буде переміщено до Кошика. Файли самих ігор залишаться недоторканими; ігри можна буде імпортувати знову.")
        : RollbackConfirmText;

    public static string RecoveryConfirmTextFor(LauncherKind launcher) => launcher == LauncherKind.Eglv2
        ? T(
            "Recovery moves the files prepared for the launcher for unfinished games to the Recycle Bin, together with temporary files and the small game-name file in .egstore, and keeps games that finished completely. The games' own files are not changed. Imports unlock afterwards.",
            "Восстановление отправит в Корзину файлы для лаунчера, созданные для незавершённых игр, вместе с временными файлами и служебным файлом в .egstore, а полностью добавленные игры оставит. Файлы самих игр не меняются. Затем импорт разблокируется.",
            "Відновлення перемістить до Кошика файли для лаунчера, створені для незавершених ігор, разом із тимчасовими файлами та службовим файлом у .egstore, а повністю додані ігри залишить. Файли самих ігор не змінюються. Потім імпорт розблокується.")
        : RecoveryConfirmText;

    /// <summary>A rollback that undoes some games: the games the launcher already added are named and kept.</summary>
    public static string RollbackSomeInLauncherNote(IReadOnlyList<GameRollbackResult> games)
    {
        var names = string.Join(", ", games.Select(g => GameName(g.Title, g.Directory)));
        return T(
            $"Already added by the launcher, so not undone: {names}. Removing a game in the launcher would also delete its files.",
            $"Уже добавлены лаунчером, их программа не отменяет: {names}. Если удалить игру в лаунчере, он сотрёт и её файлы.",
            $"Уже додані лаунчером, їх програма не скасовує: {names}. Якщо видалити гру в лаунчері, він зітре і її файли.");
    }

    public static string RollbackActionText(RollbackActionKind kind, LauncherKind launcher) =>
        launcher == LauncherKind.Eglv2 && kind == RollbackActionKind.RecycleEntry
            ? T(
                "Remove the file waiting for the launcher (moves to Recycle Bin)",
                "Убрать файл, который ждёт лаунчер (уйдёт в Корзину)",
                "Прибрати файл, що чекає на лаунчер (буде переміщено до Кошика)")
            : RollbackActionText(kind);
}
