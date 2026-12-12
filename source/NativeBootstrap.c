#ifndef UNICODE
#define UNICODE
#endif
#ifndef _UNICODE
#define _UNICODE
#endif
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <shellapi.h>
#include <shlobj.h>
#include <bcrypt.h>
#include <stdio.h>
#include <wchar.h>
#include <string.h>
#include "payload-hash.h"

static BOOL supported(DWORD release) { return release >= 528040; }
static DWORD runtime_release(void)
{
    DWORD best = 0;
    REGSAM views[] = { KEY_WOW64_64KEY, KEY_WOW64_32KEY };
    for (int index = 0; index < 2; index++) {
        HKEY key;
        if (RegOpenKeyExW(HKEY_LOCAL_MACHINE, L"SOFTWARE\\Microsoft\\NET Framework Setup\\NDP\\v4\\Full", 0, KEY_READ | views[index], &key) == ERROR_SUCCESS) {
            DWORD release = 0, size = sizeof(release), type = 0;
            if (RegQueryValueExW(key, L"Release", NULL, &type, (BYTE *)&release, &size) == ERROR_SUCCESS && type == REG_DWORD && release > best) best = release;
            RegCloseKey(key);
        }
    }
    return best;
}
static BOOL digest(const BYTE *bytes, DWORD size, wchar_t *hex)
{
    BCRYPT_ALG_HANDLE algorithm = NULL;
    BCRYPT_HASH_HANDLE handle = NULL;
    BYTE hash[32];
    if (BCryptOpenAlgorithmProvider(&algorithm, BCRYPT_SHA256_ALGORITHM, NULL, 0) < 0) return FALSE;
    NTSTATUS status = BCryptCreateHash(algorithm, &handle, NULL, 0, NULL, 0, 0);
    if (status >= 0) status = BCryptHashData(handle, (PUCHAR)bytes, size, 0);
    if (status >= 0) status = BCryptFinishHash(handle, hash, sizeof(hash), 0);
    if (handle) BCryptDestroyHash(handle);
    BCryptCloseAlgorithmProvider(algorithm, 0);
    if (status < 0) return FALSE;
    for (int index = 0; index < 32; index++) swprintf(hex + index * 2, 3, L"%02x", hash[index]);
    return TRUE;
}
static BOOL matches(const wchar_t *path, const BYTE *payload, DWORD size)
{
    BOOL same = FALSE;
    HANDLE file = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, NULL);
    if (file == INVALID_HANDLE_VALUE) return FALSE;
    LARGE_INTEGER length;
    if (GetFileSizeEx(file, &length) && length.QuadPart == size) {
        BYTE *buffer = HeapAlloc(GetProcessHeap(), 0, size);
        DWORD read = 0;
        if (buffer && ReadFile(file, buffer, size, &read, NULL) && read == size) same = memcmp(buffer, payload, size) == 0;
        if (buffer) HeapFree(GetProcessHeap(), 0, buffer);
    }
    CloseHandle(file); return same;
}
static int error_message(const wchar_t *message)
{
    MessageBoxW(NULL, message, L"Rain Strap", MB_OK | MB_ICONERROR); return 1;
}
static BOOL prepare_file(const wchar_t *directory, const wchar_t *path, const BYTE *payload, DWORD size)
{
    if (matches(path, payload, size)) return TRUE;
    wchar_t temporary[32768];
    swprintf(temporary, 32768, L"%ls\\payload-%lu.tmp", directory, (unsigned long)GetCurrentProcessId());
    HANDLE file = CreateFileW(temporary, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
    if (file == INVALID_HANDLE_VALUE) return FALSE;
    DWORD written = 0;
    BOOL ok = WriteFile(file, payload, size, &written, NULL) && written == size && FlushFileBuffers(file);
    CloseHandle(file);
    if (ok) ok = MoveFileExW(temporary, path, MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH);
    if (!ok) { DeleteFileW(temporary); return matches(path, payload, size); }
    return TRUE;
}
int WINAPI wWinMain(HINSTANCE instance, HINSTANCE previous, PWSTR arguments, int show)
{
    (void)previous; (void)show;
    DWORD release = runtime_release();
    int argc = 0;
    wchar_t **argv = CommandLineToArgvW(GetCommandLineW(), &argc);
    if (argv && argc == 3 && wcscmp(argv[1], L"--native-checks") == 0) {
        FILE *output = _wfopen(argv[2], L"wb");
        if (!output) { LocalFree(argv); return 1; }
        BOOL valid = !supported(0) && !supported(461808) && !supported(528039) && supported(528040) && supported(528049) && supported(533320);
        fprintf(output, "%s .NET 4.8 release threshold and 4.8.1 compatibility\r\nRelease=%lu\r\nSupported=%d\r\n", valid ? "PASS" : "FAIL", (unsigned long)release, supported(release));
        fclose(output); LocalFree(argv); return valid && supported(release) ? 0 : 1;
    }
    if (argv) LocalFree(argv);
#ifdef RAIN_TEST_MISSING_RUNTIME
    release = 0;
#endif
    if (!supported(release)) {
        int answer = MessageBoxW(NULL, L"\x7f3a\x5c11\x8d44\x6e90\x524d\x7f6e\xff1a.NET Framework 4.8\n\nRain Strap \x9700\x8981 .NET Framework 4.8 \x6216\x66f4\x65b0\x7248\x672c\x3002\n\x70b9\x51fb\x201c\x786e\x5b9a\x201d\x6253\x5f00\x5fae\x8f6f\x5b98\x65b9\x4e0b\x8f7d\x9875\xff0c\x5b89\x88c5\x540e\x8bf7\x91cd\x65b0\x6253\x5f00 Rain Strap\x3002\n\nMissing prerequisite: .NET Framework 4.8 or newer.\nSelect OK to open the official Microsoft download page, then restart Rain Strap after installation.", L"Rain Strap - .NET Framework 4.8", MB_OKCANCEL | MB_ICONINFORMATION);
        if (answer == IDOK) ShellExecuteW(NULL, L"open", L"https://dotnet.microsoft.com/zh-cn/download/dotnet-framework/net48", NULL, NULL, SW_SHOWNORMAL);
        return 1603;
    }
    wchar_t executable[32768], base[32768], directory[32768], core[32768], hash[65];
    DWORD length = GetModuleFileNameW(NULL, executable, 32768);
    if (!length || length >= 32768) return error_message(L"Cannot locate RainStrap.exe.");
    wcscpy(base, executable);
    wchar_t *separator = wcsrchr(base, L'\\');
    if (!separator) return 1;
    *separator = 0;
    HRSRC resource = FindResourceW(instance, MAKEINTRESOURCEW(101), RT_RCDATA);
    HGLOBAL loaded = resource ? LoadResource(instance, resource) : NULL;
    const BYTE *payload = loaded ? LockResource(loaded) : NULL;
    DWORD size = resource ? SizeofResource(instance, resource) : 0;
    if (!payload || !size || !digest(payload, size, hash) || wcscmp(hash, RAIN_PAYLOAD_HASH) != 0) return error_message(L"Rain Strap payload is damaged. Please download it again.");
    if (wcslen(base) + 180 >= 32768) return 1;
    swprintf(directory, 32768, L"%ls\\RainStrapData\\config\\runtime\\%ls", base, hash);
    int created = SHCreateDirectoryExW(NULL, directory, NULL);
    if (created != ERROR_SUCCESS && created != ERROR_ALREADY_EXISTS && created != ERROR_FILE_EXISTS)
        return error_message(L"\x65e0\x6cd5\x521b\x5efa\x914d\x7f6e\x6587\x4ef6\x5939\x3002\n\x8bf7\x5c06 RainStrap.exe \x653e\x5230\x6709\x5199\x5165\x6743\x9650\x7684\x6587\x4ef6\x5939\xff0c\x7136\x540e\x91cd\x8bd5\x3002");
    swprintf(core, 32768, L"%ls\\RainStrap.Core.exe", directory);
    if (!prepare_file(directory, core, payload, size)) return error_message(L"Cannot prepare Rain Strap runtime cache.");
    HRSRC config_resource = FindResourceW(instance, MAKEINTRESOURCEW(102), RT_RCDATA);
    HGLOBAL config_loaded = config_resource ? LoadResource(instance, config_resource) : NULL;
    const BYTE *config_payload = config_loaded ? LockResource(config_loaded) : NULL;
    DWORD config_size = config_resource ? SizeofResource(instance, config_resource) : 0;
    wchar_t config_path[32768]; swprintf(config_path, 32768, L"%ls.config", core);
    if (!config_payload || !config_size || !prepare_file(directory, config_path, config_payload, config_size)) return error_message(L"Cannot prepare Rain Strap runtime configuration.");
    size_t capacity = wcslen(core) + wcslen(arguments) + 5;
    if (capacity >= 32767) return error_message(L"Rain Strap command line is too long.");
    wchar_t *command = HeapAlloc(GetProcessHeap(), 0, capacity * sizeof(wchar_t));
    if (!command) return 1;
    swprintf(command, capacity, L"\"%ls\" %ls", core, arguments);
    STARTUPINFOW startup = {0}; startup.cb = sizeof(startup);
    PROCESS_INFORMATION process = {0};
    if (!SetEnvironmentVariableW(L"RAINSTRAP_HOST_EXECUTABLE", executable)) { HeapFree(GetProcessHeap(), 0, command); return error_message(L"Cannot identify the running Rain Strap launcher."); }
    BOOL started = CreateProcessW(core, command, NULL, NULL, FALSE, 0, NULL, NULL, &startup, &process);
    HeapFree(GetProcessHeap(), 0, command);
    if (!started) return error_message(L"Rain Strap could not start. Check antivirus quarantine and .NET Framework 4.8 installation.");
    CloseHandle(process.hThread);
    WaitForSingleObject(process.hProcess, INFINITE);
    DWORD exit_code = 1; GetExitCodeProcess(process.hProcess, &exit_code); CloseHandle(process.hProcess);
    return (int)exit_code;
}
