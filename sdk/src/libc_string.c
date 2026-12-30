/*
 * PSn00bSDK standard library
 * (C) 2019-2023 PSXSDK authors, Lameguy64, spicyjpeg - MPL licensed
 */

#include <stdint.h>
#include <stddef.h>
#include <stdlib.h>
#include <string.h>

// Uncomment to enable strtod(), strtold() and strtof(). Note that these
// string utilities.
//#define ALLOW_FLOAT

/* Character manipulation */

int isprint(int ch) {
	return (ch >= ' ') && (ch <= '~');
}

int isgraph(int ch) {
	return (ch > ' ') && (ch <= '~');
}

int isspace(int ch) {
	return (ch == ' ') || ((ch >= '\t') && (ch <= '\r'));
}

int isblank(int ch) {
	return (ch == ' ') || (ch == '\t');
}

int isalpha(int ch) {
	return ((ch >= 'A') && (ch <= 'Z')) || ((ch >= 'a') && (ch <= 'z'));
}

int isdigit(int ch) {
	return (ch >= '0') && (ch <= '9');
}

int tolower(int ch) {
	if ((ch >= 'A') && (ch <= 'Z'))
		ch += 'a' - 'A';

	return ch;
}

int toupper(int ch) {
	if ((ch >= 'a') && (ch <= 'z'))
		ch += 'A' - 'a';

	return ch;
}

/* Memory buffer manipulation */

// TODO: replace more of these with optimized assembly implementations

/*void *memset(void *dest, int ch, size_t count) {
	uint8_t *_dest = (uint8_t *) dest;

	for (; count; count--)
		*(_dest++) = (uint8_t) ch;

	return dest;
}*/

void *memcpy(void *restrict dest, const void *restrict src, size_t count) {
	uint8_t       *_dest = (uint8_t *) dest;
	const uint8_t *_src  = (const uint8_t *) src;

	for (; count; count--)
		*(_dest++) = *(_src++);

	return dest;
}

void *memccpy(void *restrict dest, const void *restrict src, int ch, size_t count) {
	uint8_t       *_dest = (uint8_t *) dest;
	const uint8_t *_src  = (const uint8_t *) src;

	for (; count; count--) {
		uint8_t a = *(_src++);

		*(_dest++) = a;
		if (a == ch)
			return (void *) _dest;
	}

	return 0;
}

void *memmove(void *dest, const void *src, size_t count) {
	uint8_t       *_dest = (uint8_t *) dest;
	const uint8_t *_src  = (const uint8_t *) src;

	if (_dest == _src)
		return dest;
	if ((_dest >= &_src[count]) || (&_dest[count] <= _src))
		return memcpy(dest, src, count);

	if (_dest < _src) { // Copy forwards
		for (; count; count--)
			*(_dest++) = *(_src++);
	} else { // Copy backwards
		_src  += count;
		_dest += count;

		for (; count; count--)
			*(--_dest) = *(--_src);
	}

	return dest;
}

int memcmp(const void *lhs, const void *rhs, size_t count) {
	const uint8_t *_lhs = (const uint8_t *) lhs;
	const uint8_t *_rhs = (const uint8_t *) rhs;

	for (; count; count--) {
		uint8_t a = *(_lhs++), b = *(_rhs++);

		if (a != b)
			return a - b;
	}

	return 0;
}

void *memchr(const void *ptr, int ch, size_t count) {
	const uint8_t *_ptr = (const uint8_t *) ptr;

	for (; count; count--, _ptr++) {
		if (*_ptr == ch)
			return (void *) _ptr;
	}

	return 0;
}

/* String manipulation */

char *strcpy(char *restrict dest, const char *restrict src) {
	char *_dest = dest;

	while (*src)
		*(_dest++) = *(src++);

	*_dest = 0;
	return dest;
}

char *strncpy(char *restrict dest, const char *restrict src, size_t count) {
	char *_dest = dest;

	for (; count && *src; count--)
		*(_dest++) = *(src++);
	for (; count; count--)
		*(_dest++) = 0;

	return dest;
}

int strcmp(const char *lhs, const char *rhs) {
	for (;;) {
		char a = *(lhs++), b = *(rhs++);

		if (a != b)
			return a - b;
		if (!a && !b)
			return 0;
	}
}

int strncmp(const char *lhs, const char *rhs, size_t count) {
	for (; count && *lhs && *rhs; count--) {
		char a = *(lhs++), b = *(rhs++);

		if (a != b)
			return a - b;
	}

	return 0;
}

char *strchr(const char *str, int ch) {
	for (; *str; str++) {
		if (*str == ch)
			return (char *) str;
	}

	return 0;
}

char *strrchr(const char *str, int ch) {
	size_t length = strlen(str);

	for (str += length; length; length--) {
		str--;
		if (*str == ch)
			return (char *) str;
	}

	return 0;
}

char *strpbrk(const char *str, const char *breakset) {
	for (; *str; str++) {
		char a = *str;

		for (const char *ch = breakset; *ch; ch++) {
			if (a == *ch)
				return (char *) str;
		}
	}

	return 0;
}

char *strstr(const char *str, const char *substr) {
	size_t length = strlen(substr);

	if (!length)
		return (char *) str;

	for (; *str; str++) {
		if (!memcmp(str, substr, length))
			return (char *) str;
	}

	return 0;
}

size_t strlen(const char *str) {
	size_t length = 0;

	for (; *str; str++)
		length++;

	return length;
}

// Non-standard, used internally
size_t strnlen(const char *str, size_t count) {
	size_t length = 0;

	for (; *str && (length < count); str++)
		length++;

	return length;
}

char *strcat(char *restrict dest, const char *restrict src) {
	char *_dest = &dest[strlen(dest)];

	while (*src)
		*(_dest++) = *(src++);

	*_dest = 0;
	return dest;
}

char *strncat(char *restrict dest, const char *restrict src, size_t count) {
	char *_dest = &dest[strlen(dest)];

	for (; count && *src; count--)
		*(_dest++) = *(src++);

	*_dest = 0;
	return dest;
}

/* char *strdup(const char *str) {
	size_t length = strlen(str) + 1;
	char   *copy  = malloc(length);

	if (!copy)
		return 0;

	memcpy(copy, str, length);
	return copy;
}
*/

/* char *strndup(const char *str, size_t count) {
	size_t length = strnlen(str, count) + 1;
	char   *copy  = malloc(length);

	if (!copy)
		return 0;

	memcpy(copy, str, length);
	return copy;
}
*/

/* String tokenizer */

static char *_strtok_ptr = 0, *_strtok_end_ptr = 0;

char *strtok(char *restrict str, const char *restrict delim) {
	if (str) {
		_strtok_ptr     = str;
		_strtok_end_ptr = &str[strlen(str)];
	}

	if (_strtok_ptr >= _strtok_end_ptr)
		return 0;
	if (!(*_strtok_ptr))
		return 0;

	char *split = strstr(_strtok_ptr, delim);
	char *token = _strtok_ptr;

	if (split) {
		*(split++)  = 0;
		_strtok_ptr = split;
	} else {
		_strtok_ptr += strlen(token);
	}

	return token;
}

/* Number parsers */

/* AU1 (16/11/2026, PS1-A01-ERR-003): o leitor herdado devolvia 0 para "05" e "010" na base 10 sem gravar o str_end,
 * aceitava letra como dígito fora da base ("12a" virava 130), não conferia o estouro e o strtol cortava o long long
 * para 32 bits. Agora segue o C: espaços, sinal, o prefixo 0x/0X (e as extensões 0b e 0o, que já existiam) só quando há
 * um dígito válido depois dele, o dígito conferido contra a base, o valor saturado no limite e o str_end no fim do
 * número (ou no começo do texto, quando não há número). Escolha mantida do SDK: na base 0, o zero na frente NÃO faz
 * octal (só o 0o faz); fica 10. */
static int valor_do_digito(char ch) {
	if (ch >= '0' && ch <= '9')
		return ch - '0';
	if (ch >= 'A' && ch <= 'Z')
		return (ch - 'A') + 10;
	if (ch >= 'a' && ch <= 'z')
		return (ch - 'a') + 10;
	return 99;
}

/* Lê o número e devolve a magnitude, saturada em max_pos (positivo) ou max_neg (a magnitude do negativo). */
static unsigned long long le_inteiro(
	const char *str, char **str_end, int base, unsigned long long max_pos, unsigned long long max_neg, int *negativo
) {
	const char *inicio = str;
	unsigned long long valor = 0;
	int estourou = 0, algum = 0;

	*negativo = 0;
	if (!str) {
		if (str_end)
			*str_end = (char *) str;
		return 0;
	}
	if (base != 0 && (base < 2 || base > 36)) {
		if (str_end)
			*str_end = (char *) inicio;
		return 0;
	}

	while (isspace(*str))
		str++;
	if (*str == '-' || *str == '+') {
		*negativo = (*str == '-');
		str++;
	}

	if (str[0] == '0') {
		char p = str[1];
		if ((p == 'x' || p == 'X') && (base == 0 || base == 16) && valor_do_digito(str[2]) < 16) {
			base = 16;
			str += 2;
		} else if ((p == 'b' || p == 'B') && (base == 0 || base == 2) && valor_do_digito(str[2]) < 2) {
			base = 2;
			str += 2;
		} else if ((p == 'o' || p == 'O') && (base == 0 || base == 8) && valor_do_digito(str[2]) < 8) {
			base = 8;
			str += 2;
		}
	}
	if (!base)
		base = 10;

	unsigned long long limite = *negativo ? max_neg : max_pos;
	unsigned long long corte  = limite / (unsigned long long) base;
	int resto = (int) (limite % (unsigned long long) base);

	for (;; str++) {
		int d = valor_do_digito(*str);
		if (d >= base)
			break;
		algum = 1;
		if (estourou || valor > corte || (valor == corte && d > resto))
			estourou = 1;
		else
			valor = valor * (unsigned long long) base + (unsigned long long) d;
	}

	if (str_end)
		*str_end = (char *) (algum ? str : inicio);
	return estourou ? limite : valor;
}

long long strtoll(const char *restrict str, char **restrict str_end, int base) {
	int neg;
	unsigned long long m = le_inteiro(str, str_end, base, 0x7FFFFFFFFFFFFFFFULL, 0x8000000000000000ULL, &neg);
	return neg ? (long long) (0ULL - m) : (long long) m;
}

long strtol(const char *restrict str, char **restrict str_end, int base) {
	/* o limite é o do long (32 bits no R3000), não o corte do long long */
	int neg;
	unsigned long long m = le_inteiro(str, str_end, base, 0x7FFFFFFFULL, 0x80000000ULL, &neg);
	return neg ? (long) (0UL - (unsigned long) m) : (long) m;
}

