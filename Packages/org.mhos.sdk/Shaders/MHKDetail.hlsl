#ifndef MHK_DETAIL_INCLUDED
#define MHK_DETAIL_INCLUDED

float _MHKDetailCut;

#define MHK_DETAIL_REDUCED (_MHKDetailCut > 0.5)
#define MHK_DETAIL_LOW (_MHKDetailCut > 1.5)

#endif
