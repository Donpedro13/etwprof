#ifndef ETWP_GLOBAL_STREAMS_HPP
#define ETWP_GLOBAL_STREAMS_HPP

#include "OStream.hpp"

#include <windows.h>

namespace ETWP {

// These might be called once before using COut() or CErr()
void InitCOut (HANDLE handle = INVALID_HANDLE_VALUE);
void InitCErr (HANDLE handle = INVALID_HANDLE_VALUE);

OStream& COut ();
OStream& CErr ();

}

#endif  // #ifndef ETWP_GLOBAL_STREAMS_HPP