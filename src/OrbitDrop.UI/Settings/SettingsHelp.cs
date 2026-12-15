namespace OrbitDrop.UI.Settings;

/// <summary>A tip shown behind a setting's ? button and in search results; Guide is a page on the website.</summary>
public sealed record SettingHelp(string[] Tips, string? Guide = null, string? GuideTitle = null, string Keywords = "");
/// The ? tips and search words for each setting, keyed by the row's title as it reads in Settings. Tips are ideas for
/// </summary>
public static class SettingsHelp
{
    public const string Site = "https://orbitdrop.essam.biz";
    public static string GuideUrl(string slug) => $"{Site}/guides/{slug}?cid=app-tip";

    public static readonly Dictionary<string, SettingHelp> ByTitle = new(StringComparer.OrdinalIgnoreCase)
    {
        // General
        ["Work only in File Explorer"] = new(["Design in Photoshop, Figma or Illustrator? Turn this on so Shift-dragging layers there never opens the wheel.", "Drags from File Explorer and the desktop still work as usual."], Keywords: "photoshop figma illustrator other apps accident by mistake"),
        ["Launch at Windows sign-in"] = new(["Leave it on so the wheel is ready the moment you drag a file.", "OrbitDrop rests in the notification area and uses almost no memory until you need it."], Keywords: "startup boot autostart start with windows"),
        ["Show completion notifications"] = new(["Turn it off if you convert a lot and don't need the card each time. Problems are still always shown."], Keywords: "toast popup card done finished notification"),
        ["Show new files in File Explorer"] = new(["Great for batches: convert 20 photos and the folder opens with the new files already selected, ready to drag into an email."], Keywords: "reveal open folder select result"),
        ["Undo button"] = new(["Changed your mind? Undo sends what OrbitDrop just made to the Recycle Bin.", "Your originals are never touched, with or without Undo."], Keywords: "undo mistake revert recycle bin"),

        // Appearance
        ["Theme"] = new(["System follows Windows: light by day, dark by night if you've set that up in Windows."], Keywords: "dark mode light mode night colours colors"),
        ["Use Windows accent colour"] = new(["The wheel and buttons take the colour you picked in Windows Settings › Personalisation › Colours."], Keywords: "accent color colour tint blue"),
        ["Wheel size"] = new(["Large is easier on touchscreens and big monitors. Compact suits small laptop screens."], Keywords: "bigger smaller scale size touch"),
        ["Reduce motion"] = new(["Turns off the wheel's spring and fades, for a calmer screen or a slower PC."], Keywords: "animation motion accessibility"),

        // Shortcuts
        ["Wheel key"] = new(["Start dragging a file, tap Shift once, and keep holding the mouse button. Let go over an option.", "Pick Ctrl if another app already uses Shift while dragging."], "webp-to-jpg", "Convert WebP to JPG in one drag", "shift ctrl drag trigger open wheel"),
        ["Click instead of holding"] = new(["Handy on a touchpad: drop the file in the wheel's centre and it stays open, then click an option."], Keywords: "touchpad hold click keep open"),
        ["Keyboard shortcut"] = new(["Select files in File Explorer and press it: no dragging at all.", "Click it and press a mouse side button to open the wheel from your mouse."], "mouse-side-buttons", "Use your mouse's side buttons", "hotkey ctrl alt space keys mouse button"),
        ["Use the file under the pointer"] = new(["Rest the pointer on a file and press the shortcut: OrbitDrop selects it and opens the wheel, with no click first.", "Pointing at one of several selected files keeps them all. It works for your own shortcuts too.", "With nothing under the pointer, it uses what's selected, as before."], Keywords: "hover point mouse over select click selective mode without clicking"),
        ["Paste as a file"] = new(["Copy a picture from a website, a screenshot or some text, open a folder in File Explorer and press Ctrl + V: it's saved there as a PNG or a .txt file.", "Copied files paste as usual. In the address bar or while renaming, Ctrl + V pastes text as always."], Keywords: "paste clipboard save image screenshot text file ctrl v"),
        ["Use the clipboard"] = new(["Take a screenshot with Win + Shift + S, then press the shortcut with nothing selected: save it as a JPG, copy its text or remove its background.", "Works with copied files too."], Keywords: "screenshot paste copy clipboard image"),
        ["Right-click menu"] = new(["Right-click any file in File Explorer and choose OrbitDrop: the wheel opens right there, no keys needed."], Keywords: "context menu right click explorer"),

        // Wheel
        ["Put my last choice first"] = new(["If you convert the same way every time, this saves a move: your last choice sits at the top."], Keywords: "recent last used favourite favorite"),
        ["Show estimated size"] = new(["Hover a format or Compress and see how big the result will be before you choose."], "compress-image", "Compress an image without losing quality", "size estimate how big megabytes mb"),

        // Conversions
        ["Where new files are saved"] = new(["Beside the original is easiest to find. Pick a folder (like Desktop › Converted) to keep everything in one place."], Keywords: "output folder save location destination"),
        ["JPG quality"] = new(["High looks perfect. Balanced is often half the size, and most people can't tell the difference.", "Sending lots of photos by email? Pick Smaller."], "compress-image", "Compress an image without losing quality", "quality compression jpeg size"),

        // Advanced
        ["Extended drag detection"] = new(["Try it if the wheel doesn't open when you drag from one particular app."], Keywords: "drag not working other apps detect"),
        ["Detailed logging"] = new(["Only needed when you report a problem: it helps find what went wrong. Logs never leave your PC."], Keywords: "log logs debug problem report bug"),
        ["Sync with a folder"] = new(["Pick a folder in OneDrive, Dropbox or Google Drive, then pick the same folder on each PC.", "No cloud? A network folder, a USB stick or Syncthing work too.", "Folders, Dock apps and your purchase stay on each PC."], Keywords: "sync cloud onedrive dropbox google drive syncthing nextcloud other pc devices same settings"),
        ["Settings code"] = new(["Send the code to yourself on WhatsApp, Discord or email, then click Paste code on the other PC.", "It's only your choices: no files, no folders, nothing personal."], Keywords: "sync code copy paste transfer move other pc"),
        ["Export or import a file"] = new(["Setting up a new PC? Export here, import there, and it's set up like before."], Keywords: "sync export import backup file new pc transfer"),
        ["Settings backups"] = new(["Didn't like a change after an update or import? Restore the copy from before it.", "Restoring backs up your current settings first, so it can be undone too."], Keywords: "sync backup restore undo update previous old settings"),
        ["Open data folders"] = new(["The settings file and logs live here, if you're ever asked for them."], Keywords: "logs settings file appdata folder"),
        ["Reset all settings"] = new(["A clean start. Your files aren't affected."], Keywords: "reset defaults factory clear"),

        // About
        ["Get help or report a problem"] = new(["Something not working? This opens a short form with OrbitDrop's version already filled in. You'll get a reply by email."], Keywords: "help support bug contact problem feedback email"),
        ["Check for updates automatically"] = new(["One small check a day, nothing about you is sent."], Keywords: "update updates version new"),
    };

    /// <summary>Things people search for that live on pages built in code or inside the wheel.</summary>
    public static readonly (string Page, string Title, string Hint, SettingHelp Help)[] Extra =
    [
        ("Shortcuts", "Mouse side buttons", "Any shortcut can be a mouse button: click a shortcut, then press the button.",
            new(["Select a photo, press the side button, and the convert wheel opens right there."], "mouse-side-buttons", "Use your mouse's side buttons", "mouse button side back forward mouse4 mouse5")),
        ("Wheel", "Hide or reorder options", "Drag & arrange: turn options off or drag them where you want them.",
            new(["Hide the formats you never use, so the ones you do are bigger and quicker to hit."], Keywords: "hide remove reorder arrange order slices customise customize")),
        ("KeysPage", "Keys", "Every OrbitDrop key in one place: change one, turn one off, see if another app uses it.",
            new(["A key clashes with Photoshop or Word? Turn it off here, or pick another.", "Keys of wheels you don't use stay free for your other apps.", "Sleep in these apps: OrbitDrop keeps out of the way in games and apps you choose."], Keywords: "keys shortcuts hotkeys clash conflict photoshop word turn off disable ctrl alt sleep pause exceptions exclude ignore game games apps quiet")),
        ("Shortcuts", "Save a link as PDF", "Copy a link, press Ctrl + Alt + Space, then PDF: the whole page is saved as a PDF. Dragging a link from the browser works too.",
            new(["Uses Windows' own web engine, or Chrome, Brave or Vivaldi: the Edge browser isn't needed."], Keywords: "link url web page website save pdf print browser article")),
    ];
}
