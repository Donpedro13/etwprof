#include "GlobalStreams.hpp"

#include "OStream.hpp"

namespace ETWP {

OStream& COut ()
{
    static OStream gCOut (GetStdHandle (STD_OUTPUT_HANDLE));

    return gCOut;
}

OStream& CErr ()
{
    static OStream gCErr (GetStdHandle (STD_ERROR_HANDLE));

    return gCErr;
}

}   // namespace ETWP