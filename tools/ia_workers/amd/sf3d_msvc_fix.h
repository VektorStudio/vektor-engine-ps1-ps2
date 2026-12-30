// O c10.dll da roda da AMD (ROCm 7.2.1 para Windows) não exporta o construtor herdado de c10::ValueError, que o MSVC
// importa: o TORCH_CHECK_VALUE vira o TORCH_CHECK (o erro chega ao Python como RuntimeError em vez de ValueError).
#pragma once
#include <c10/util/Exception.h>
#undef TORCH_CHECK_VALUE
#define TORCH_CHECK_VALUE(cond, ...) TORCH_CHECK(cond, __VA_ARGS__)
