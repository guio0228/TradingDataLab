#pragma once
#include <cstdint>
#ifdef _WIN32
#ifdef TRADING_DATA_NATIVE_EXPORTS
#define TDL_API extern "C" __declspec(dllexport)
#else
#define TDL_API extern "C" __declspec(dllimport)
#endif
#else
#define TDL_API extern "C"
#endif

enum TdlError : int32_t { TDL_SUCCESS = 0, TDL_INVALID_API_KEY = 1, TDL_INVALID_SESSION = 2, TDL_ACCOUNT_NOT_FOUND = 3, TDL_INVALID_ARGUMENT = 4 };
struct TdlAccountSnapshot { char account_id[32]; char group[32]; char currency[8]; double balance; double equity; double margin; int64_t updated_unix_milliseconds; };
TDL_API TdlError tdl_login(const char* api_key, void** session);
TDL_API TdlError tdl_logout(void* session);
TDL_API TdlError tdl_get_account_snapshot(void* session, const char* account_id, TdlAccountSnapshot* snapshot);

