/* orwf - Animacao hierarquica (ANM / chunk 0x1B) (MIT) */
#include "orwf_internal.h"

#define KEYFRAME_SIZE 36u   /* tempo + quaternion + translacao + anterior */

orwf_err orwf_anim_read(orwf_arena *a, const orwf_chunk *c, orwf_anim **out)
{
    orwf_anim *an;
    orwf_rd r;
    int32_t i;
    *out = NULL;
    if (!c || c->type != ORWF_ID_ANIMANIMATION || c->is_container) return ORWF_ERR_BADCHUNK;
    an = (orwf_anim *)orwf_alloc(a, sizeof *an);
    if (!an) return ORWF_ERR_NOMEM;
    an->version = orwf_version_of(c->libid);
    an->build = orwf_build_of(c->libid);
    rd_init(&r, c->data, c->size);
    an->anim_version = rd_i32(&r);
    an->type_id = rd_i32(&r);
    an->num_frames = rd_i32(&r);
    an->flags = rd_i32(&r);
    an->duration = rd_f32(&r);
    if (r.err || an->num_frames < 0) return ORWF_ERR_TRUNCATED;
    if (an->type_id == 1 && rd_left(&r) == (size_t)an->num_frames * KEYFRAME_SIZE) {
        an->frames = (orwf_keyframe *)orwf_alloc(a, ((size_t)an->num_frames + 1) * sizeof(orwf_keyframe));
        if (!an->frames) return ORWF_ERR_NOMEM;
        for (i = 0; i < an->num_frames; i++) {
            orwf_keyframe *k = &an->frames[i];
            int32_t prev;
            k->time = rd_f32(&r);
            k->q[0] = rd_f32(&r); k->q[1] = rd_f32(&r); k->q[2] = rd_f32(&r); k->q[3] = rd_f32(&r);
            k->t[0] = rd_f32(&r); k->t[1] = rd_f32(&r); k->t[2] = rd_f32(&r);
            /* deslocamento em bytes do quadro anterior do mesmo osso; nos
             * primeiros quadros de cada osso o valor e lixo e e preservado */
            prev = rd_i32(&r);
            if (prev >= 0 && prev % (int32_t)KEYFRAME_SIZE == 0 &&
                prev / (int32_t)KEYFRAME_SIZE < i) {
                k->prev = prev / (int32_t)KEYFRAME_SIZE; k->prev_raw = 0;
            } else {
                k->prev = -1; k->prev_raw = prev;
            }
        }
    } else {
        /* Outros esquemas (ex.: comprimido) sao preservados sem alteracao. */
        an->raw_size = (uint32_t)rd_left(&r);
        an->raw_frames = (uint8_t *)orwf_alloc(a, an->raw_size);
        if (!an->raw_frames) return ORWF_ERR_NOMEM;
        rd_bytes(&r, an->raw_frames, an->raw_size);
    }
    *out = an;
    return r.err ? ORWF_ERR_TRUNCATED : ORWF_OK;
}

orwf_err orwf_anim_write(orwf_arena *a, const orwf_anim *an, orwf_chunk **out)
{
    orwf_wr w;
    int32_t i;
    wr_init(&w);
    wr_i32(&w, an->anim_version); wr_i32(&w, an->type_id);
    wr_i32(&w, an->num_frames); wr_i32(&w, an->flags); wr_f32(&w, an->duration);
    if (an->frames) {
        for (i = 0; i < an->num_frames; i++) {
            const orwf_keyframe *k = &an->frames[i];
            wr_f32(&w, k->time);
            wr_f32(&w, k->q[0]); wr_f32(&w, k->q[1]); wr_f32(&w, k->q[2]); wr_f32(&w, k->q[3]);
            wr_f32(&w, k->t[0]); wr_f32(&w, k->t[1]); wr_f32(&w, k->t[2]);
            wr_i32(&w, k->prev >= 0 ? k->prev * (int32_t)KEYFRAME_SIZE : k->prev_raw);
        }
    } else {
        wr_bytes(&w, an->raw_frames, an->raw_size);
    }
    *out = wr_to_leaf(a, &w, ORWF_ID_ANIMANIMATION, orwf_make_libid(an->version, an->build));
    return *out ? ORWF_OK : ORWF_ERR_NOMEM;
}
