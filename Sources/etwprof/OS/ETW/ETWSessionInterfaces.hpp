#ifndef ETWP_ETW_SESSION_INTERFACES_HPP
#define ETWP_ETW_SESSION_INTERFACES_HPP

#define INITGUID
#include <windows.h>
#include <evntrace.h>

#include <optional>
#include <string>

#include "Utility/Macros.hpp"

namespace ETWP {

struct ETWSessionBufferInfo {
    ULONG bufferSizeKB;
    ULONG minimumBuffers;
    ULONG maximumBuffers;
    ULONG freeBuffers;
};

class IETWSession {
public:
    ETWP_DISABLE_COPY_AND_MOVE (IETWSession);

    IETWSession () = default;

    virtual std::wstring GetName () const = 0;

    virtual bool Start () = 0;
    virtual bool Stop () = 0;

    virtual TRACEHANDLE GetNativeHandle () const = 0;

    // Only available while the session is running
    virtual std::optional<ETWSessionBufferInfo> GetBufferInfo () const = 0;

    // Only available after the session was successfully stopped
    virtual std::optional<ULONG> GetEventsLost () const = 0;

    virtual ~IETWSession ();
};

class IKernelETWSession : public virtual IETWSession {
public:
    virtual ULONG GetKernelFlags () const = 0;

    virtual ~IKernelETWSession ();
};

class IUserETWSession : public virtual IETWSession {
public:
    virtual bool EnableProvider (LPCGUID pProviderID,
                                 bool collectStacks,
                                 UCHAR level = TRACE_LEVEL_VERBOSE,
                                 ULONGLONG mathcAnyKeyword = 0,
                                 ULONGLONG mathcAllKeyword = 0) = 0;

    virtual bool DisableProvider (LPCGUID pProviderID) = 0;

    virtual ~IUserETWSession ();
};

}   // namespace ETWP

#endif  // #ifndef ETWP_ETW_SESSION_INTERFACES_HPP