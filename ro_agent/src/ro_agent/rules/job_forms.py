"""Which form of a job somebody has: gear above level 99 is made for some of them only.

The bits are ITEMJ_* of rathena src/map/itemdb.hpp, who counts as what is in pc.cpp pc_isItemClass (Renewal), and the
numbers of the jobs are in src/common/mmo.hpp.
"""

from __future__ import annotations

from typing import Final

NORMAL, UPPER, BABY, THIRD, THIRD_UPPER, THIRD_BABY, FOURTH = (1 << bit for bit in range(7))

_FORMS: Final = (
    (UPPER, (range(4001, 4023),)),
    (BABY, (range(4023, 4046), range(4220, 4239))),
    # The mounted ones stand in pairs: the plain one, then the reborn one.
    (THIRD, (range(4054, 4060), range(4066, 4073), range(4080, 4088, 2), (4190, 4239, 4240, 4243))),
    (THIRD_UPPER, (range(4060, 4066), range(4073, 4080), range(4081, 4089, 2))),
    (THIRD_BABY, (range(4096, 4113), (4191, 4241, 4242, 4244))),
    (FOURTH, (range(4252, 4265), range(4278, 4282), range(4302, 4309), (4316,))),
)
_FORM_OF: Final = {job: form for form, jobs in _FORMS for some in jobs for job in some}


def form_of(job_id: int) -> int:
    return _FORM_OF.get(job_id, NORMAL)
