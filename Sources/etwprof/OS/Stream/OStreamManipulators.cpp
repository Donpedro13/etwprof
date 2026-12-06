#include "OStreamManipulators.hpp"

#include "OStream.hpp"

namespace ETWP {

void Clearl (OStream* stream)
{
    stream->ClearLine ();
}

void Endl (OStream* stream)
{
    stream->Write (EOL);
}

void ColorReset (OStream* stream)
{
    stream->ResetColors ();
}

void FgColorReset (OStream* stream)
{
    stream->ResetForegroundColor ();
}

void FgColorBlack (OStream* stream)
{
    stream->SetForegroundColor (ConsoleColor::Black);
}

void FgColorBlue (OStream* stream)
{
    stream->SetForegroundColor (ConsoleColor::Blue);
}

void FgColorDarkBlue (OStream* stream)
{
    stream->SetForegroundColor (ConsoleColor::DarkBlue);
}

void FgColorCyan (OStream* stream)
{
    stream->SetForegroundColor (ConsoleColor::Cyan);
}

void FgColorDarkCyan (OStream* stream)
{
    stream->SetForegroundColor (ConsoleColor::DarkCyan);
}

void FgColorGray (OStream* stream)
{
    stream->SetForegroundColor (ConsoleColor::Gray);
}

void FgColorDarkGray (OStream* stream)
{
    stream->SetForegroundColor (ConsoleColor::DarkGray);
}

void FgColorGreen (OStream* stream)
{
    stream->SetForegroundColor (ConsoleColor::Green);
}

void FgColorDarkGreen (OStream* stream)
{
    stream->SetForegroundColor (ConsoleColor::DarkGreen);
}

void FgColorMagenta (OStream* stream)
{
    stream->SetForegroundColor (ConsoleColor::Magenta);
}

void FgColorDarkMagenta (OStream* stream)
{
    stream->SetForegroundColor (ConsoleColor::DarkMagenta);
}

void FgColorRed (OStream* stream)
{
    stream->SetForegroundColor (ConsoleColor::Red);
}

void FgColorDarkRed (OStream* stream)
{
    stream->SetForegroundColor (ConsoleColor::DarkRed);
}

void FgColorWhite (OStream* stream)
{
    stream->SetForegroundColor (ConsoleColor::White);
}

void FgColorYellow (OStream* stream)
{
    stream->SetForegroundColor (ConsoleColor::Yellow);
}

void FgColorDarkYellow (OStream* stream)
{
    stream->SetForegroundColor (ConsoleColor::DarkYellow);
}

void BgColorReset (OStream* stream)
{
    stream->ResetBackgroundColor ();
}

void BgColorBlack (OStream* stream)
{
    stream->SetBackgroundColor (ConsoleColor::Black);
}

void BgColorBlue (OStream* stream)
{
    stream->SetBackgroundColor (ConsoleColor::Blue);
}

void BgColorDarkBlue (OStream* stream)
{
    stream->SetBackgroundColor (ConsoleColor::DarkBlue);
}

void BgColorCyan (OStream* stream)
{
    stream->SetBackgroundColor (ConsoleColor::Cyan);
}

void BgColorDarkCyan (OStream* stream)
{
    stream->SetBackgroundColor (ConsoleColor::DarkCyan);
}

void BgColorGray (OStream* stream)
{
    stream->SetBackgroundColor (ConsoleColor::Gray);
}

void BgColorDarkGray (OStream* stream)
{
    stream->SetBackgroundColor (ConsoleColor::DarkGray);
}

void BgColorGreen (OStream* stream)
{
    stream->SetBackgroundColor (ConsoleColor::Green);
}

void BgColorDarkGreen (OStream* stream)
{
    stream->SetBackgroundColor (ConsoleColor::DarkGreen);
}

void BgColorMagenta (OStream* stream)
{
    stream->SetBackgroundColor (ConsoleColor::Magenta);
}

void BgColorDarkMagenta (OStream* stream)
{
    stream->SetBackgroundColor (ConsoleColor::DarkMagenta);
}

void BgColorRed (OStream* stream)
{
    stream->SetBackgroundColor (ConsoleColor::Red);
}

void BgColorDarkRed (OStream* stream)
{
    stream->SetBackgroundColor (ConsoleColor::DarkRed);
}

void BgColorWhite (OStream* stream)
{
    stream->SetBackgroundColor (ConsoleColor::White);
}

void BgColorYellow (OStream* stream)
{
    stream->SetBackgroundColor (ConsoleColor::Yellow);
}

void BgColorDarkYellow (OStream* stream)
{
    stream->SetBackgroundColor (ConsoleColor::DarkYellow);
}

}   // namespace ETWP