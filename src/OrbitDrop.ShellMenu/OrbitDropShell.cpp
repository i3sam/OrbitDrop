// OrbitDrop's entry in File Explorer's right-click menu: a minimal IExplorerCommand.
//
// Explorer loads this DLL only to show "OrbitDrop" in the menu. Choosing it hands the selected paths to the running
// OrbitDrop (WM_COPYDATA to its message window), starting OrbitDrop first if needed. Nothing else happens in
// Explorer: no file is opened or read here, and the work all runs in OrbitDrop itself.
//
// Registered by the Microsoft Store package's manifest (Windows 11's main menu) or, for the GitHub version, by
// OrbitDrop under HKEY_CURRENT_USER (the classic menu). Built by build/shell/build-shell.ps1 (static CRT, x64).

#include <windows.h>
#include <shlobj.h>
#include <shobjidl.h>
#include <shlwapi.h>
#include <appmodel.h>
#include <new>
#include <string>
#include <vector>

// {EF221BF9-D0CA-4698-95F2-5452942E7A5E}: "OrbitDrop" (opens the wheel for the files)
static const CLSID CLSID_OrbitDropCommand = { 0xef221bf9, 0xd0ca, 0x4698, { 0x95, 0xf2, 0x54, 0x52, 0x94, 0x2e, 0x7a, 0x5e } };
// {6A3F9D21-4C8B-4E57-A1D3-9B2E7C5F0A18}: "Lock with OrbitDrop" (asks for a password and locks them)
static const CLSID CLSID_LockCommand = { 0x6a3f9d21, 0x4c8b, 0x4e57, { 0xa1, 0xd3, 0x9b, 0x2e, 0x7c, 0x5f, 0x0a, 0x18 } };
// {3C9E1B47-8F2D-4A6B-9E5C-1D7F4A2B8C63}: "Edit with OrbitDrop" (opens pictures and videos in the OrbitDrop Editor, 1.0)
static const CLSID CLSID_EditCommand = { 0x3c9e1b47, 0x8f2d, 0x4a6b, { 0x9e, 0x5c, 0x1d, 0x7f, 0x4a, 0x2b, 0x8c, 0x63 } };

static const wchar_t* const MessageWindowTitle = L"OrbitDrop.MessageWindow"; // OrbitDrop's hidden message window
static const ULONG_PTR OpenFilesMessage = 0x0D0F;                           // COPYDATASTRUCT.dwData: "open these"
static const ULONG_PTR LockFilesMessage = 0x0D11;                           // COPYDATASTRUCT.dwData: "lock these"
static const ULONG_PTR EditFilesMessage = 0x0D12;                           // COPYDATASTRUCT.dwData: "edit these"

enum Kind { Open = 0, Lock = 1, Edit = 2 };

// The Editor's files: pictures, videos and PDFs (shown only when the first selected item is one of these).
static bool Editable(const wchar_t* path)
{
    const wchar_t* dot = wcsrchr(path, L'.');
    if (!dot) return false;
    static const wchar_t* const kinds[] = { L".jpg", L".jpeg", L".jfif", L".png", L".webp", L".heic", L".heif", L".avif", L".bmp", L".gif", L".tif", L".tiff", L".ico",
        L".mp4", L".mov", L".m4v", L".mkv", L".avi", L".wmv", L".webm", L".3gp", L".pdf" }; // 1.0: PDFs open in the Editor's PDF pages
    for (auto k : kinds) if (_wcsicmp(dot, k) == 0) return true;
    return false;
}
static const DWORD MaxItems = 500;

static HMODULE g_module = nullptr;
static LONG g_refs = 0; // live objects, plus hand-overs still running: the DLL stays loaded until they finish

static std::wstring ModuleDirectory()
{
    wchar_t path[MAX_PATH * 4];
    DWORD n = GetModuleFileNameW(g_module, path, ARRAYSIZE(path));
    std::wstring s(path, n);
    size_t slash = s.find_last_of(L'\\');
    return slash == std::wstring::npos ? s : s.substr(0, slash);
}

// Settings → Shortcuts → "Show in the right-click menu" (OrbitDrop writes 0 when it's off).
static bool EnabledInSettings()
{
    DWORD value = 1, size = sizeof(value);
    if (RegGetValueW(HKEY_CURRENT_USER, L"Software\\OrbitDrop", L"ContextMenu", RRF_RT_REG_DWORD, nullptr, &value, &size) != ERROR_SUCCESS)
        return true;
    return value != 0;
}

// "Lock with OrbitDrop" / "Edit with OrbitDrop" in OrbitDrop's language (Settings › Appearance › Language), written by the app; English without it.
static std::wstring MenuTitle(const wchar_t* value, const wchar_t* english)
{
    wchar_t text[256] = {};
    DWORD size = sizeof(text);
    if (RegGetValueW(HKEY_CURRENT_USER, L"Software\\OrbitDrop", value, RRF_RT_REG_SZ, nullptr, text, &size) == ERROR_SUCCESS && text[0])
        return text;
    return english;
}

static std::vector<std::wstring> PathsOf(IShellItemArray* items)
{
    std::vector<std::wstring> paths;
    DWORD count = 0;
    if (!items || FAILED(items->GetCount(&count))) return paths;
    for (DWORD i = 0; i < count && i < MaxItems; i++)
    {
        IShellItem* item = nullptr;
        if (FAILED(items->GetItemAt(i, &item))) continue;
        PWSTR path = nullptr;
        if (SUCCEEDED(item->GetDisplayName(SIGDN_FILESYSPATH, &path)) && path)
        {
            paths.emplace_back(path);
            CoTaskMemFree(path);
        }
        item->Release();
    }
    return paths;
}

static bool SendPaths(const std::vector<std::wstring>& paths, ULONG_PTR message)
{
    HWND window = FindWindowW(nullptr, MessageWindowTitle);
    if (!window) return false;
    std::wstring payload;
    for (const auto& p : paths) { payload += p; payload.push_back(L'\0'); }
    COPYDATASTRUCT data{ message, static_cast<DWORD>((payload.size() + 1) * sizeof(wchar_t)), payload.data() };
    DWORD_PTR result = 0;
    AllowSetForegroundWindow(ASFW_ANY); // the wheel opens in front
    return SendMessageTimeoutW(window, WM_COPYDATA, 0, reinterpret_cast<LPARAM>(&data), SMTO_ABORTIFHUNG, 5000, &result) && result;
}

// Starts OrbitDrop quietly: through its package when it's the Store version (so it runs as itself), otherwise the
// OrbitDrop.exe next to this DLL.
static bool StartOrbitDrop()
{
    UINT32 length = 0;
    if (GetCurrentPackageFamilyName(&length, nullptr) == ERROR_INSUFFICIENT_BUFFER)
    {
        std::wstring family(length, L'\0');
        if (GetCurrentPackageFamilyName(&length, family.data()) == ERROR_SUCCESS)
        {
            family.resize(wcslen(family.c_str()));
            std::wstring aumid = family + L"!OrbitDrop";
            IApplicationActivationManager* manager = nullptr;
            bool ok = false;
            if (SUCCEEDED(CoCreateInstance(CLSID_ApplicationActivationManager, nullptr, CLSCTX_LOCAL_SERVER, IID_PPV_ARGS(&manager))))
            {
                DWORD pid = 0;
                ok = SUCCEEDED(manager->ActivateApplication(aumid.c_str(), L"--background", AO_NONE, &pid));
                manager->Release();
            }
            return ok;
        }
    }
    std::wstring exe = ModuleDirectory() + L"\\OrbitDrop.exe";
    std::wstring command = L"\"" + exe + L"\" --background";
    STARTUPINFOW si{ sizeof(si) };
    PROCESS_INFORMATION pi{};
    if (!CreateProcessW(exe.c_str(), command.data(), nullptr, nullptr, FALSE, 0, nullptr, nullptr, &si, &pi)) return false;
    CloseHandle(pi.hThread);
    CloseHandle(pi.hProcess);
    return true;
}

struct Handover { std::vector<std::wstring> paths; ULONG_PTR message; };

static DWORD WINAPI HandOver(void* parameter)
{
    auto* work = static_cast<Handover*>(parameter);
    HRESULT co = CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
    if (!SendPaths(work->paths, work->message) && StartOrbitDrop())
    {
        // Wait (up to 15 s) for OrbitDrop to be ready, then hand the files over.
        for (int i = 0; i < 150 && !SendPaths(work->paths, work->message); i++) Sleep(100);
    }
    if (SUCCEEDED(co)) CoUninitialize();
    delete work;
    InterlockedDecrement(&g_refs);
    return 0;
}

class OrbitDropCommand final : public IExplorerCommand
{
    LONG _refs = 1;
    Kind _kind; // "OrbitDrop", "Lock with OrbitDrop" or "Edit with OrbitDrop"
public:
    explicit OrbitDropCommand(Kind kind) : _kind(kind) { InterlockedIncrement(&g_refs); }
    ~OrbitDropCommand() { InterlockedDecrement(&g_refs); }

    IFACEMETHODIMP QueryInterface(REFIID riid, void** ppv) override
    {
        if (!ppv) return E_POINTER;
        if (riid == IID_IUnknown || riid == __uuidof(IExplorerCommand)) { *ppv = static_cast<IExplorerCommand*>(this); AddRef(); return S_OK; }
        *ppv = nullptr;
        return E_NOINTERFACE;
    }
    IFACEMETHODIMP_(ULONG) AddRef() override { return InterlockedIncrement(&_refs); }
    IFACEMETHODIMP_(ULONG) Release() override { LONG r = InterlockedDecrement(&_refs); if (!r) delete this; return r; }

    IFACEMETHODIMP GetTitle(IShellItemArray*, PWSTR* name) override { if (_kind == Lock) return SHStrDupW(MenuTitle(L"LockMenuTitle", L"Lock with OrbitDrop").c_str(), name); if (_kind == Edit) return SHStrDupW(MenuTitle(L"EditMenuTitle", L"Edit with OrbitDrop").c_str(), name); return SHStrDupW(L"OrbitDrop", name); }
    IFACEMETHODIMP GetIcon(IShellItemArray*, PWSTR* icon) override { return SHStrDupW((ModuleDirectory() + L"\\OrbitDrop.exe,0").c_str(), icon); }
    IFACEMETHODIMP GetToolTip(IShellItemArray*, PWSTR* tip) override { *tip = nullptr; return E_NOTIMPL; }
    IFACEMETHODIMP GetCanonicalName(GUID* name) override { *name = _kind == Lock ? CLSID_LockCommand : _kind == Edit ? CLSID_EditCommand : CLSID_OrbitDropCommand; return S_OK; }
    IFACEMETHODIMP GetFlags(EXPCMDFLAGS* flags) override { *flags = ECF_DEFAULT; return S_OK; }
    IFACEMETHODIMP EnumSubCommands(IEnumExplorerCommand** commands) override { *commands = nullptr; return E_NOTIMPL; }

    IFACEMETHODIMP GetState(IShellItemArray* items, BOOL, EXPCMDSTATE* state) override
    {
        *state = ECS_HIDDEN;
        if (!EnabledInSettings() || !items) return S_OK;
        DWORD count = 0;
        if (FAILED(items->GetCount(&count)) || count == 0) return S_OK;
        IShellItem* first = nullptr;
        if (SUCCEEDED(items->GetItemAt(0, &first)))
        {
            SFGAOF attributes = 0;
            if (SUCCEEDED(first->GetAttributes(SFGAO_FILESYSTEM, &attributes)) && (attributes & SFGAO_FILESYSTEM))
            {
                *state = ECS_ENABLED;
                if (_kind == Edit)
                {
                    PWSTR path = nullptr;
                    if (FAILED(first->GetDisplayName(SIGDN_FILESYSPATH, &path)) || !Editable(path)) *state = ECS_HIDDEN;
                    CoTaskMemFree(path);
                }
            }
            first->Release();
        }
        return S_OK;
    }

    IFACEMETHODIMP Invoke(IShellItemArray* items, IBindCtx*) override
    {
        auto paths = PathsOf(items);
        if (paths.empty()) return S_OK;
        // Hand over on a thread of its own: starting OrbitDrop can take a moment, and Explorer must never wait.
        auto* work = new (std::nothrow) Handover{ std::move(paths), _kind == Lock ? LockFilesMessage : _kind == Edit ? EditFilesMessage : OpenFilesMessage };
        if (!work) return E_OUTOFMEMORY;
        InterlockedIncrement(&g_refs);
        HANDLE thread = CreateThread(nullptr, 0, HandOver, work, 0, nullptr);
        if (!thread) { delete work; InterlockedDecrement(&g_refs); return HRESULT_FROM_WIN32(GetLastError()); }
        CloseHandle(thread);
        return S_OK;
    }
};

class ClassFactory final : public IClassFactory
{
    LONG _refs = 1;
    Kind _kind;
public:
    explicit ClassFactory(Kind kind) : _kind(kind) {}
    IFACEMETHODIMP QueryInterface(REFIID riid, void** ppv) override
    {
        if (!ppv) return E_POINTER;
        if (riid == IID_IUnknown || riid == IID_IClassFactory) { *ppv = static_cast<IClassFactory*>(this); AddRef(); return S_OK; }
        *ppv = nullptr;
        return E_NOINTERFACE;
    }
    IFACEMETHODIMP_(ULONG) AddRef() override { return InterlockedIncrement(&_refs); }
    IFACEMETHODIMP_(ULONG) Release() override { LONG r = InterlockedDecrement(&_refs); if (!r) delete this; return r; }

    IFACEMETHODIMP CreateInstance(IUnknown* outer, REFIID riid, void** ppv) override
    {
        *ppv = nullptr;
        if (outer) return CLASS_E_NOAGGREGATION;
        auto* command = new (std::nothrow) OrbitDropCommand(_kind);
        if (!command) return E_OUTOFMEMORY;
        HRESULT hr = command->QueryInterface(riid, ppv);
        command->Release();
        return hr;
    }
    IFACEMETHODIMP LockServer(BOOL lock) override { lock ? InterlockedIncrement(&g_refs) : InterlockedDecrement(&g_refs); return S_OK; }
};

STDAPI DllGetClassObject(REFCLSID clsid, REFIID riid, void** ppv)
{
    *ppv = nullptr;
    if (clsid != CLSID_OrbitDropCommand && clsid != CLSID_LockCommand && clsid != CLSID_EditCommand) return CLASS_E_CLASSNOTAVAILABLE;
    auto* factory = new (std::nothrow) ClassFactory(clsid == CLSID_LockCommand ? Lock : clsid == CLSID_EditCommand ? Edit : Open);
    if (!factory) return E_OUTOFMEMORY;
    HRESULT hr = factory->QueryInterface(riid, ppv);
    factory->Release();
    return hr;
}

STDAPI DllCanUnloadNow() { return g_refs == 0 ? S_OK : S_FALSE; }

BOOL APIENTRY DllMain(HMODULE module, DWORD reason, LPVOID)
{
    if (reason == DLL_PROCESS_ATTACH) { g_module = module; DisableThreadLibraryCalls(module); }
    return TRUE;
}
