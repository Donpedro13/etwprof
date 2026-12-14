#ifndef ETWP_OSTREAM_HPP
#define ETWP_OSTREAM_HPP    

#include <memory>
#include <string>

#include "StreamCommon.hpp"
#include "OStreamManipulators.hpp"

#include "Utility/Macros.hpp"

namespace ETWP {

// Unbuffered output stream with a HANDLE target (or an in-memory string)
// If this class turns out to be a bottleneck, there is plenty of room
//   for optimizations, and/or we could introduce buffering.
class OStream final {
public:
    enum class Encoding {
        Automatic,
        UTF_8,
        UTF_16,
        Environment  // Console's CP or CP_ACP
    };

    enum class Type {
        Console,
        File,
        Pipe,
        Memory,
        Other
    };

	// The HANDLE is not owned by this class
    explicit OStream (HANDLE handle);
    // All output is appended to buffer (formatting, e.g. colors, is discarded). The buffer is not owned by this class.
    explicit OStream (std::wstring& buffer);

    // Disabled operations
    OStream () = delete;
    ETWP_DISABLE_COPY_AND_MOVE (OStream);

    Type GetType () const;

    void Write (const std::wstring& string);
    void WriteLine (const std::wstring& string);
    void Write (const wchar_t* pString);
    void WriteLine (const wchar_t* pString);
    void Write (wchar_t wChar);

    // Duplicate all output to pStream (which may be of a different Type), or
    //   stop duplicating if pStream is nullptr. pStream must outlive the tee.
    void Tee (OStream* pStream);

    void ClearLine ();

    OStream& operator<< (const std::wstring& string);
    OStream& operator<< (const wchar_t* pString);
    OStream& operator<< (wchar_t wChar);
    OStream& operator<< (OStreamManipulator manipulator);

    void SetForegroundColor (ConsoleColor newColor);
    void SetBackgroundColor (ConsoleColor newColor);
    void ResetColors ();
    void ResetForegroundColor ();
    void ResetBackgroundColor ();

private:
    HANDLE   m_handle = INVALID_HANDLE_VALUE;
    Encoding m_encoding;
    Type     m_type;

    WORD     m_origBgColor;
    WORD     m_origFgColor;

    OStream* m_pTee;

    std::wstring* m_pBuffer = nullptr;  // For Type::Memory

    // For Tee support
    template <typename... Params, typename... Args>
    void Broadcast (void (OStream::*impl)(Params...), const Args&... args)
    {
        for (OStream* pStream = this; pStream != nullptr; pStream = pStream->m_pTee)
            (pStream->*impl) (args...);
    }

    void WriteImpl (const std::wstring& string);
    void ClearLineImpl ();
    void SetForegroundColorImpl (ConsoleColor newColor);
    void SetBackgroundColorImpl (ConsoleColor newColor);
    void ResetForegroundColorImpl ();
    void ResetBackgroundColorImpl ();

    WORD ClearForegroundColor (WORD attributes);
    WORD ClearBackgroundColor (WORD attributes);

    void ResolveEncoding ();
    void InitType ();

    // These functions are helpers; they are not meant to convert
    void WriteBytesThroughFile (const void* pBytes, DWORD nBytes);
    void WriteUTF16ThroughConsole (const wchar_t* pString);
    void WriteANSIThroughConsole (const char* pString);
};

}   // namespace ETWP

#endif  // #ifndef ETWP_OSTREAM_HPP