#include "OStream.hpp"

#include <memory>
#include <stdexcept>

#include "OStreamManipulators.hpp"
#include "Utility/Asserts.hpp"

namespace ETWP {

namespace {

std::unique_ptr<char> UTF16ToMultiByte (UINT codePage, const wchar_t* pString)
{
    int requiredBufferSize = WideCharToMultiByte (codePage,
                                                  0,
                                                  pString,
                                                  -1,
                                                  nullptr,
                                                  0, // No conversion; just get the buffer size
                                                  nullptr,
                                                  FALSE);

    std::unique_ptr<char> pBuffer (new char[requiredBufferSize]);

    WideCharToMultiByte (codePage,
                         0,
                         pString,
                         -1,
                         pBuffer.get (),
                         requiredBufferSize,
                         nullptr,
                         FALSE);

    return pBuffer;
}

const WORD ForegroundColorMap[] = {
    0,                                                                          /*Black*/
    FOREGROUND_INTENSITY | FOREGROUND_BLUE,                                     /*Blue*/
    FOREGROUND_BLUE,                                                            /*DarkBlue*/
    FOREGROUND_INTENSITY | FOREGROUND_GREEN | FOREGROUND_BLUE,                  /*Cyan*/
    FOREGROUND_GREEN | FOREGROUND_BLUE,                                         /*DarkCyan*/
    FOREGROUND_INTENSITY,                                                       /*Gray*/
    FOREGROUND_RED | FOREGROUND_GREEN | FOREGROUND_BLUE,                        /*DarkGray*/
    FOREGROUND_INTENSITY | FOREGROUND_GREEN,                                    /*Green*/
    FOREGROUND_GREEN,                                                           /*DarkGreen*/
    FOREGROUND_INTENSITY | FOREGROUND_RED | FOREGROUND_BLUE,                    /*Magenta*/
    FOREGROUND_RED | FOREGROUND_BLUE,                                           /*DarkMagenta*/
    FOREGROUND_INTENSITY | FOREGROUND_RED,                                      /*Red*/
    FOREGROUND_RED,                                                             /*DarkRed*/
    FOREGROUND_INTENSITY | FOREGROUND_RED | FOREGROUND_GREEN | FOREGROUND_BLUE, /*White*/
    FOREGROUND_INTENSITY | FOREGROUND_RED | FOREGROUND_GREEN,                   /*Yellow*/
    FOREGROUND_RED | FOREGROUND_GREEN                                           /*DarkYellow*/
};

const WORD BackgroundColorMap[] = {
    0,                                                                          /*Black*/
    BACKGROUND_INTENSITY | BACKGROUND_BLUE,                                     /*Blue*/
    BACKGROUND_BLUE,                                                            /*DarkBlue*/
    BACKGROUND_INTENSITY | BACKGROUND_GREEN | BACKGROUND_BLUE,                  /*Cyan*/
    BACKGROUND_GREEN | BACKGROUND_BLUE,                                         /*DarkCyan*/
    BACKGROUND_INTENSITY,                                                       /*Gray*/
    BACKGROUND_RED | BACKGROUND_GREEN | BACKGROUND_BLUE,                        /*DarkGray*/
    BACKGROUND_INTENSITY | BACKGROUND_GREEN,                                    /*Green*/
    BACKGROUND_GREEN,                                                           /*DarkGreen*/
    BACKGROUND_INTENSITY | BACKGROUND_RED | BACKGROUND_BLUE,                    /*Magenta*/
    BACKGROUND_RED | BACKGROUND_BLUE,                                           /*DarkMagenta*/
    BACKGROUND_INTENSITY | BACKGROUND_RED,                                      /*Red*/
    BACKGROUND_RED,                                                             /*DarkRed*/
    BACKGROUND_INTENSITY | BACKGROUND_RED | BACKGROUND_GREEN | BACKGROUND_BLUE, /*White*/
    BACKGROUND_INTENSITY | BACKGROUND_RED | BACKGROUND_GREEN,                   /*Yellow*/
    BACKGROUND_RED | BACKGROUND_GREEN                                           /*DarkYellow*/
};

constexpr WORD kForegroundBits = FOREGROUND_BLUE        |
                                 FOREGROUND_GREEN       |
                                 FOREGROUND_RED         |
                                 FOREGROUND_INTENSITY;

constexpr WORD kBackgroundBits = BACKGROUND_BLUE        |
                                 BACKGROUND_GREEN       |
                                 BACKGROUND_RED         |
                                 BACKGROUND_INTENSITY;

}   // namespace

OStream::OStream (HANDLE handle):
    m_handle (handle),
	m_pTee (nullptr) 
{
    if (ETWP_ERROR (m_handle == INVALID_HANDLE_VALUE))
        throw std::runtime_error ("Invalid handle");

    InitType ();
    ResolveEncoding ();

    CONSOLE_SCREEN_BUFFER_INFO consoleBufferInfo;
    GetConsoleScreenBufferInfo (m_handle, &consoleBufferInfo);

    m_origBgColor = consoleBufferInfo.wAttributes & kBackgroundBits;
    m_origFgColor = consoleBufferInfo.wAttributes & kForegroundBits;
}

OStream::OStream (std::wstring& buffer):
    m_encoding (Encoding::UTF_16),
    m_type (Type::Memory),
    m_handle (nullptr),
    m_pTee (nullptr),
    m_pBuffer (&buffer)
{
}

OStream::Type OStream::GetType () const
{
    return m_type;
}

void OStream::Tee (OStream* pStream)
{
    for (OStream* pCurrent = pStream; pCurrent != nullptr; pCurrent = pCurrent->m_pTee) {
        if (ETWP_ERROR (pCurrent == this))  // Would cause infinite output duplication
            return;
    }

    m_pTee = pStream;
}

void OStream::Write (const std::wstring& string)
{
    Broadcast (&OStream::WriteImpl, string);
}

void OStream::WriteImpl (const std::wstring& string)
{
    if (m_type == Type::Memory) {
        *m_pBuffer += string;

        return;
    }

    if (m_encoding == Encoding::UTF_16) {
        if (GetType () == Type::Console) {
            WriteUTF16ThroughConsole (string.c_str ());
        } else {
            WriteBytesThroughFile (string.c_str (),
                                   static_cast<DWORD> (string.length () * sizeof (wchar_t)));
        }
    } else if (m_encoding == Encoding::UTF_8) {
        // If someone writes to the console (and not a file or pipe)
        //   using UTF-8, that could only possibly work if the code page is
        //   UTF-8. That's so uncommon that it's worth an assert.
        ETWP_ASSERT (GetType () != Type::Console);

        std::unique_ptr<char> pBuffer = UTF16ToMultiByte (CP_UTF8, string.c_str ());

        if (GetType () == Type::Console)
            WriteANSIThroughConsole (pBuffer.get ());
        else
            WriteBytesThroughFile (pBuffer.get (), static_cast<DWORD> (strlen (pBuffer.get ())));
    } else if (m_encoding == Encoding::Environment) {
        if (GetType () == Type::Console) {
            std::unique_ptr<char> pBuffer = UTF16ToMultiByte (GetConsoleOutputCP (), string.c_str ());

            WriteANSIThroughConsole (pBuffer.get ());
        } else {
            std::unique_ptr<char> pBuffer = UTF16ToMultiByte (CP_ACP, string.c_str ());

            WriteBytesThroughFile (pBuffer.get (), static_cast<DWORD> (strlen (pBuffer.get ())));
        }
    }
}

void OStream::WriteLine (const std::wstring& string)
{
    Write (string + EOL);
}

void OStream::Write (const wchar_t* pString)
{
    Write (std::wstring (pString));
}

void OStream::WriteLine (const wchar_t* pString)
{
    WriteLine (std::wstring (pString));
}

void OStream::Write (wchar_t wChar)
{
    Write (std::wstring (1, wChar));
}

void OStream::ClearLine ()
{
    Broadcast (&OStream::ClearLineImpl);
}

void OStream::ClearLineImpl ()
{
    if (m_type != Type::Console)
        return;

    CONSOLE_SCREEN_BUFFER_INFO csbi;
    if (ETWP_ERROR (!GetConsoleScreenBufferInfo (m_handle, &csbi)))
        return;

    const DWORD lineLength = csbi.dwSize.X;
    COORD lineStartCoord = csbi.dwCursorPosition;
    lineStartCoord.X = 0;

    // Writing \r would also work, but we have lineStartCoord at hand already...
    if (ETWP_ERROR (!SetConsoleCursorPosition (m_handle, lineStartCoord)))
        return;

    DWORD nCharsWritten = 0;
    if (ETWP_ERROR (!FillConsoleOutputCharacterW (m_handle, L' ', lineLength, lineStartCoord, &nCharsWritten)))
        return;

    ETWP_ASSERT (nCharsWritten == lineLength);

    ETWP_VERIFY (SetConsoleCursorPosition (m_handle, lineStartCoord));
}

OStream& OStream::operator<< (const std::wstring& string)
{
    Write (string);

    return *this;
}

OStream& OStream::operator<< (const wchar_t* pString)
{
    Write (pString);

    return *this;
}

OStream& OStream::operator<< (wchar_t wChar)
{
    Write (wChar);

    return *this;
}

OStream& OStream::operator<< (OStreamManipulator manipulator)
{
    manipulator (this);

    return *this;
}

void OStream::ResetColors ()
{
	ResetForegroundColor ();
	ResetBackgroundColor ();
}

void OStream::SetForegroundColor (ConsoleColor newColor)
{
	Broadcast (&OStream::SetForegroundColorImpl, newColor);
}

void OStream::SetBackgroundColor (ConsoleColor newColor)
{
	Broadcast (&OStream::SetBackgroundColorImpl, newColor);
}

void OStream::ResetForegroundColor ()
{
	Broadcast (&OStream::ResetForegroundColorImpl);
}

void OStream::ResetBackgroundColor ()
{
	Broadcast (&OStream::ResetBackgroundColorImpl);
}

void OStream::SetForegroundColorImpl (ConsoleColor newColor)
{
	if (m_type != Type::Console)
		return;

	ResetForegroundColorImpl ();

    CONSOLE_SCREEN_BUFFER_INFO consoleBufferInfo;
    GetConsoleScreenBufferInfo (m_handle, &consoleBufferInfo);

    WORD newAttributes = ClearForegroundColor(consoleBufferInfo.wAttributes);
    newAttributes |= ForegroundColorMap[static_cast<size_t> (newColor)];

    SetConsoleTextAttribute (m_handle, newAttributes);
}

void OStream::SetBackgroundColorImpl (ConsoleColor newColor)
{
	if (m_type != Type::Console)
		return;

    CONSOLE_SCREEN_BUFFER_INFO consoleBufferInfo;
    GetConsoleScreenBufferInfo (m_handle, &consoleBufferInfo);

    WORD newAttributes = ClearBackgroundColor(consoleBufferInfo.wAttributes);
    newAttributes |= BackgroundColorMap[static_cast<size_t> (newColor)];

    SetConsoleTextAttribute (m_handle, newAttributes);
}

void OStream::ResetForegroundColorImpl ()
{
	if (m_type != Type::Console)
		return;

    CONSOLE_SCREEN_BUFFER_INFO consoleBufferInfo;
    GetConsoleScreenBufferInfo (m_handle, &consoleBufferInfo);
    WORD newAttributes = ClearForegroundColor (consoleBufferInfo.wAttributes);
    newAttributes |= m_origFgColor;

    SetConsoleTextAttribute (m_handle, newAttributes);
}

void OStream::ResetBackgroundColorImpl ()
{
	if (m_type != Type::Console)
		return;

    CONSOLE_SCREEN_BUFFER_INFO consoleBufferInfo;
    GetConsoleScreenBufferInfo (m_handle, &consoleBufferInfo);
    WORD newAttributes = ClearBackgroundColor (consoleBufferInfo.wAttributes);
    newAttributes |= m_origBgColor;

    SetConsoleTextAttribute (m_handle, newAttributes);
}

WORD OStream::ClearForegroundColor (WORD attributes)
{
    return attributes & ~kForegroundBits;
}

WORD OStream::ClearBackgroundColor (WORD attributes)
{
    return attributes & ~kBackgroundBits;
}

void OStream::ResolveEncoding ()
{
    // In case of a console, we output UTF-16, UTF-8 otherwise (file, pipe, etc.)
    switch (GetType ()) {
        case Type::Console:
            m_encoding = Encoding::UTF_16;

            break;
        default:
			m_encoding = Encoding::UTF_8;

			break;
    }
}

void OStream::InitType ()
{
	DWORD type = GetFileType (m_handle);
	if (type == FILE_TYPE_DISK) {
		m_type = Type::File;
	}
	else if (type == FILE_TYPE_PIPE) {
        m_type = Type::Pipe;
	} else {
        // Note: FILE_TYPE_CHAR could be other types than just console, so we (ab)use GetConsoleMode instead...
		DWORD dummy;
        m_type = GetConsoleMode (m_handle, &dummy) ? Type::Console : Type::Other;
	}
}

void OStream::WriteBytesThroughFile (const void* pBytes, DWORD nBytes)
{
    ETWP_VERIFY (WriteFile (m_handle, pBytes, nBytes, nullptr, nullptr));
}

void OStream::WriteUTF16ThroughConsole (const wchar_t* pString)
{
    ETWP_VERIFY (WriteConsoleW (m_handle,
                                pString,
                                static_cast<DWORD> (wcslen (pString)),
                                nullptr,
                                nullptr));
}

void OStream::WriteANSIThroughConsole (const char* pString)
{
    ETWP_VERIFY (WriteConsoleA (m_handle,
                                pString,
                                static_cast<DWORD> (strlen (pString)),
                                nullptr,
                                nullptr));
}

}   // namespace ETWP