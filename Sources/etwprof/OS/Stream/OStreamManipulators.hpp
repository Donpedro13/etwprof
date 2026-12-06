#ifndef ETWP_OSTREAM_MANIPULATORS_HPP
#define ETWP_OSTREAM_MANIPULATORS_HPP

namespace ETWP {

class OStream;

using OStreamManipulator = void (*)(OStream*);

void Clearl (OStream* stream);
void Endl (OStream* stream);

void ColorReset (OStream* stream);

void FgColorReset (OStream* stream);
void FgColorBlack (OStream* stream);
void FgColorBlue (OStream* stream);
void FgColorDarkBlue (OStream* stream);
void FgColorCyan (OStream* stream);
void FgColorDarkCyan (OStream* stream);
void FgColorGray (OStream* stream);
void FgColorDarkGray (OStream* stream);
void FgColorGreen (OStream* stream);
void FgColorDarkGreen (OStream* stream);
void FgColorMagenta (OStream* stream);
void FgColorDarkMagenta (OStream* stream);
void FgColorRed (OStream* stream);
void FgColorDarkRed (OStream* stream);
void FgColorWhite (OStream* stream);
void FgColorYellow (OStream* stream);
void FgColorDarkYellow (OStream* stream);

void BgColorReset (OStream* stream);
void BgColorBlack (OStream* stream);
void BgColorBlue (OStream* stream);
void BgColorDarkBlue (OStream* stream);
void BgColorCyan (OStream* stream);
void BgColorDarkCyan (OStream* stream);
void BgColorGray (OStream* stream);
void BgColorDarkGray (OStream* stream);
void BgColorGreen (OStream* stream);
void BgColorDarkGreen (OStream* stream);
void BgColorMagenta (OStream* stream);
void BgColorDarkMagenta (OStream* stream);
void BgColorRed (OStream* stream);
void BgColorDarkRed (OStream* stream);
void BgColorWhite (OStream* stream);
void BgColorYellow (OStream* stream);
void BgColorDarkYellow (OStream* stream);

}   // namespace ETWP

#endif  // #ifndef ETWP_OSTREAM_MANIPULATORS_HPP