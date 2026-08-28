#include "TradingDataNative.h"
#include <chrono>
#include <cstring>
#include <new>
namespace { struct Session { uint64_t marker = 0x54444c534553534e; }; constexpr uint64_t marker = 0x54444c534553534e; }

TdlError tdl_login(const char* api_key, void** session) {
    if (api_key == nullptr || session == nullptr) return TDL_INVALID_ARGUMENT;
    *session = nullptr;
    if (std::strcmp(api_key, "demo-api-key") != 0) return TDL_INVALID_API_KEY;
    auto value = new (std::nothrow) Session();
    if (value == nullptr) return TDL_INVALID_ARGUMENT;
    *session = value; return TDL_SUCCESS;
}
TdlError tdl_logout(void* session) {
    if (session == nullptr) return TDL_INVALID_SESSION;
    auto value = static_cast<Session*>(session);
    if (value->marker != marker) return TDL_INVALID_SESSION;
    value->marker = 0; delete value; return TDL_SUCCESS;
}
TdlError tdl_get_account_snapshot(void* session, const char* account_id, TdlAccountSnapshot* snapshot) {
    if (session == nullptr || account_id == nullptr || snapshot == nullptr) return TDL_INVALID_ARGUMENT;
    if (static_cast<Session*>(session)->marker != marker) return TDL_INVALID_SESSION;
    if (std::strcmp(account_id, "1001") != 0) return TDL_ACCOUNT_NOT_FOUND;
    std::memset(snapshot, 0, sizeof(TdlAccountSnapshot));
    std::strncpy(snapshot->account_id, "1001", sizeof(snapshot->account_id) - 1);
    std::strncpy(snapshot->group, "native-demo", sizeof(snapshot->group) - 1);
    std::strncpy(snapshot->currency, "USD", sizeof(snapshot->currency) - 1);
    snapshot->balance = 10000.0; snapshot->equity = 10420.0; snapshot->margin = 1200.0;
    snapshot->updated_unix_milliseconds = std::chrono::duration_cast<std::chrono::milliseconds>(std::chrono::system_clock::now().time_since_epoch()).count();
    return TDL_SUCCESS;
}

