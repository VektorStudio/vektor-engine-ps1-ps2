/* printf.c
 *
 * Inherited from the PSXSDK C library
 */

#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <stdarg.h>

// Uncomment to enable support for %f.
//#define ALLOW_FLOAT

#define SPRINTF_ALT_FLAG			(1<<0)
#define SPRINTF_ZERO_FLAG			(1<<1)
#define SPRINTF_NEGFIELD_FLAG			(1<<2)
#define SPRINTF_SPACE_FLAG			(1<<3)
#define SPRINTF_SIGN_FLAG			(1<<4)

// sprintf() macros to calculate the real padding and to write it
// these were made to not repeat the code in the function
// they can only be used in sprintf()

// sprintf macros START

/* AU1 (16/11/2026, PS1-A01-ERR-001): as casas decimais saem de divisões sucessivas em 32 bits. A versão herdada
 * calculava 10^x num unsigned long (32 bits) com x até 19 e estourava: de 276.447.232 em diante o %d e o %u saíam com
 * lixo de até 20 dígitos (e a conta da largura também). Grava os dígitos ao contrário em tmp (no máximo 10) e devolve
 * quantos são. */
static int digitos_decimais(unsigned long v, char *tmp)
{
	int n = 0;

	do
	{
		tmp[n++] = (char)('0' + (v % 10u));
		v /= 10u;
	} while(v);

	return n;
}

#define calculate_real_padding() \
	ndig = digitos_decimais(arg, dig); \
	pad_quantity -= ndig; \
	if(pad_quantity < 0) pad_quantity = 0;

#define write_decimal_digits() \
	for(x = ndig - 1; x >= 0; x--) \
		put_in_string(string, ssz, dig[x], string_pos++);

/*#define calculate_real_padding_hex() \
	for (x = 0; x < 8; x++) \
	{ \
		if(x == 0) \
			pad_quantity--; \
		else \
		{ \
		if((arg >> (x * 4)) & 0xf) \
			pad_quantity--; \
		} \
	}*/
	
#define calculate_real_padding_hex() \
	last = 0; \
	for (x = 0; x < 8; x++) \
		if((arg >> (x * 4)) & 0xf) \
			last = x; \
	\
	pad_quantity = (pad_quantity - 1) - last; \
	if(pad_quantity < 0) pad_quantity = 0;

#define calculate_real_padding_bin() \
	last = 0; \
	for (x = 0; x < 32; x++) \
		if((arg >> x) & 1) \
			last = x; \
	\
	pad_quantity = (pad_quantity - 1) - last; \
	if(pad_quantity < 0) pad_quantity = 0;

#define write_padding() \
	if(!(flags & SPRINTF_NEGFIELD_FLAG)) \
		for(x = 0; x < pad_quantity; x++) \
		{ \
			if(flags & SPRINTF_ZERO_FLAG) \
					put_in_string(string, ssz, '0', string_pos++); \
			else \
					put_in_string(string, ssz, ' ', string_pos++); \
		}

#define write_neg_padding() \
	if(flags & SPRINTF_NEGFIELD_FLAG) \
	{ \
		for(x = 0; x < pad_quantity; x++) \
			put_in_string(string, ssz, ' ', string_pos++);\
	}

// sprintf macros END

enum
{
	SPRINTF_SIZE_CHAR,
	SPRINTF_SIZE_SHORT,
	SPRINTF_SIZE_INT,
	SPRINTF_SIZE_LONG,
	SPRINTF_SIZE_LONG_LONG,
};

unsigned int get_arg_in_size(int size, unsigned long *arg, unsigned int check_sign)
{
	int s = 0;

	switch(size)
	{
		case SPRINTF_SIZE_CHAR:
			*arg &= 0xff;
			
			if(check_sign)
			{
				if(*arg & (1<<7))
				{
					*arg |= 0xffffff00;
					*arg = ~(*arg - 1);
					s = 1;
				}
			}
		break;
		case SPRINTF_SIZE_SHORT:
			*arg &= 0xffff;
			
			if(check_sign)
			{
				if(*arg & (1<<15))
				{
					*arg |= 0xffff0000;
					*arg = ~(*arg - 1);
					s = 1;
				}
			}
		break;

// sizeof(long) == sizeof(int) on 32bit, so this will suffice for the psx

		case SPRINTF_SIZE_INT:
		case SPRINTF_SIZE_LONG:
			*arg &= 0xffffffff;

			if(check_sign)
			{
				if(*arg & (1<<31))
				{
					//*arg |= (long long)0xffffffff00000000;
					*arg = ~(*arg - 1);
					s = 1;
				}
			}
		break;

		/*case SPRINTF_SIZE_LONG_LONG:
			if(check_sign)
			{
				if(*arg & ((long long)1<<63))
				{
					*arg = ~(*arg - 1);
					s = 1;
				}
			}
		break;*/
	}
	
	return s;
}	

int put_in_string(char *string, unsigned int sz, char c, unsigned int pos)
{
	if(pos>=sz)
		return 0;
	else
		string[pos] = c;
		
	return 1;
}

int libc_ulltoa(unsigned long i, char *dst, int n)
{
	/* AU1 (PS1-A01-ERR-001): o mesmo estouro do 10^x; agora pelos dígitos de digitos_decimais. O contrato é o de
	 * antes: grava no máximo n caracteres, põe o '\0' se sobrar lugar e devolve quantos gravou. */
	char tmp[12];
	int nd = digitos_decimais(i, tmp);
	int n2 = 0;

	while(nd > 0 && n2 != n)
		dst[n2++] = tmp[--nd];

	if(n2 != n) dst[n2] = 0;

	return n2;
}

/* ALLOW_FLOAT purged for Zero FPU */

int vsnprintf(char *string, unsigned int size, const char *fmt, va_list ap)
{
	int string_pos,fmt_pos;
	int l;
	unsigned long arg;
	unsigned char *argcp;
	unsigned char *argcp_tmp;
	int directive_coming = 0;
	int flags = 0;
	int argsize = 2; // int
	int x, y;
	int empty_digit;
	int ssz = size - 1;
	int zero_flag_imp = 0;
	int pad_quantity = 0;
	int last;
	char dig[12]; /* os dígitos decimais ao contrário (AU1) */
	int ndig;

	// C11: required to check these cases and return error if detected
	if (string == NULL || fmt == NULL || size == 0) { return -1; }
	
	l = strlen(fmt);
	
	string_pos = 0;
	
	for(fmt_pos=0;fmt_pos<l;fmt_pos++)
	{
		if(directive_coming)
		{
			switch(fmt[fmt_pos])
			{
				case '%':
					put_in_string(string, ssz, '%', string_pos++);
					directive_coming = 0;
				break;
				case ' ':
					flags |= SPRINTF_SPACE_FLAG;
				break;
				case '#': // Specify alternate form
					flags |= SPRINTF_ALT_FLAG;
				break;
				case '+': // Specify sign in signed conversions
					flags |= SPRINTF_SIGN_FLAG;
				break;
				case '0': // Padding with zeros...
					if(zero_flag_imp == 0)
					{
						flags |= SPRINTF_ZERO_FLAG;
						zero_flag_imp = 1;
						//printf("Zero padding enabled!\n"); 
					}
					else
					{
						pad_quantity *= 10;
						//printf("pad_quantity = %d\n", pad_quantity);
					}	
				break;
				case '1' ... '9': // '...' cases are a GNU extension,
				                  // but they simplify a lot 
				                  
				        pad_quantity *= 10;
				        pad_quantity += fmt[fmt_pos] - '0';
				        zero_flag_imp = 1;
				        
				        //printf("pad_quantity = %d\n", pad_quantity);
				break;
				case '-': // Negative field flag
					if(flags & SPRINTF_ZERO_FLAG)
						flags &= ~SPRINTF_ZERO_FLAG;
				
					flags |= SPRINTF_NEGFIELD_FLAG;
				break;
				case 'h': // Half argument size
					if(argsize) argsize--;
				break;
				case 'l': // Double argument size
					if(argsize < 2) argsize = 2;
					//else if(argsize < SPRINTF_SIZE_LONG_LONG) argsize++;
				break;
				case 'd': // signed decimal
				case 'i':
					empty_digit = 1;
				
					//printf("argsize = %d\n", argsize);

					//if(argsize < SPRINTF_SIZE_LONG_LONG)
					arg = (unsigned long)va_arg(ap, unsigned long);
					//else
					//	arg = va_arg(ap, unsigned long);

					/* AU1 (16/11/2026, PS1-A01-ERR-006): o sinal sai depois dos espaços da largura e antes dos zeros,
					 * como no C ("%12d" de -1 = "          -1"; "%012d" = "-00000000001"). A versão herdada escrevia o
					 * sinal antes de tudo e o espaço ficava entre o sinal e o número ("-          1"). */
					{
						char sinal = 0;

						if(get_arg_in_size(argsize, &arg, 1))
							sinal = '-';
						else if(flags & SPRINTF_SIGN_FLAG)
							sinal = '+';

						if(sinal)
							pad_quantity--;

						calculate_real_padding();

						if(sinal && (flags & SPRINTF_ZERO_FLAG))
							put_in_string(string, ssz, sinal, string_pos++);
						write_padding();
						if(sinal && !(flags & SPRINTF_ZERO_FLAG))
							put_in_string(string, ssz, sinal, string_pos++);
					}
					write_decimal_digits();

					/*if(flags & SPRINTF_NEGFIELD_FLAG)
					{
						for(x = 0; x < pad_quantity; x++)
								put_in_string(string, ssz, ' ', string_pos++);
					}*/
					write_neg_padding();
					
					directive_coming = 0;
				break;
				case 'u': // unsigned decimal
					empty_digit = 1;
				
					//if(argsize < SPRINTF_SIZE_LONG_LONG)
					arg = (unsigned long)va_arg(ap, unsigned int);
					//else
					//arg = va_arg(ap, unsigned long long);
				
					get_arg_in_size(argsize, &arg, 0);
				
					calculate_real_padding();
					write_padding();
					write_decimal_digits();

					write_neg_padding();

					directive_coming = 0;
				break;		
				case 'x': // Hexadecimal
				case 'X': // Hexadecimal with big letters
				case 'p': // Hexadecimal with small letters with '0x' prefix
					empty_digit = 1;

					//if(argsize < SPRINTF_SIZE_LONG_LONG)
					arg = (unsigned long)va_arg(ap, unsigned int);
					//else
					//	arg = va_arg(ap, unsigned long int);

					get_arg_in_size(argsize, &arg, 0);
				
					if(fmt_pos == 'p')
						flags |= SPRINTF_ALT_FLAG;
				
					if(flags & SPRINTF_ALT_FLAG)
					{
						put_in_string(string, ssz, '0', string_pos++);
						
						if(fmt[fmt_pos] == 'X')
							put_in_string(string, ssz, 'X', string_pos++);
						else
							put_in_string(string, ssz, 'x', string_pos++);
					}
				
					calculate_real_padding_hex();
					write_padding();

					for(x=7;x>=0;x--)
					{
						y = arg >> (x << 2);
						y &= 0xf;
						
						if(y>=1)
							empty_digit = 0;
						
						if(empty_digit == 0 || x == 0)
						{
							if(y>=0 && y<=9)
								put_in_string(string, ssz, y + '0', string_pos++);
							else if(y>=0xA && y<=0xF)
							{
								if(fmt[fmt_pos] == 'X')
									put_in_string(string, ssz, (y - 0xa) + 'A', string_pos++);
								else
									put_in_string(string, ssz, (y - 0xa) + 'a', string_pos++);
							}
						}
					}
				
					write_neg_padding();

					directive_coming = 0;
				break;
				case 'c': // character
					arg = va_arg(ap, int);
				
					put_in_string(string, ssz, arg & 0xff, string_pos++);
					
					directive_coming = 0;
				break;
				case 's': // string
					argcp = (unsigned char *) va_arg(ap, char *);
					argcp_tmp = argcp;
				
					if(argcp == NULL)
					{
						// Non standard extension, but supported by Linux and the BSDs.
					
						put_in_string(string, ssz, '(', string_pos++);
						put_in_string(string, ssz, 'n', string_pos++);
						put_in_string(string, ssz, 'u', string_pos++);
						put_in_string(string, ssz, 'l', string_pos++);
						put_in_string(string, ssz, 'l', string_pos++);
						put_in_string(string, ssz, ')', string_pos++);
						
						directive_coming = 0;
						break;
					}
				
					while(*argcp_tmp)
					{
						if(pad_quantity > 0) pad_quantity--;
						argcp_tmp++;
					}
					
					if(!(flags & SPRINTF_NEGFIELD_FLAG))
					{
						while(pad_quantity > 0)
						{
							put_in_string(string,ssz, ' ', string_pos++);
							pad_quantity--;
						}
					}
					
					while(*argcp)
					{
						put_in_string(string, ssz, *argcp, string_pos++);
						argcp++;
					}
					
					if(flags & SPRINTF_NEGFIELD_FLAG)
					{
						while(pad_quantity > 0)
						{
							put_in_string(string,ssz, ' ', string_pos++);
							pad_quantity--;
						}
					}
						
					directive_coming = 0;
				break;
				case 'o': // Octal
					empty_digit = 1;
					
					//if(argsize < SPRINTF_SIZE_LONG_LONG)
					arg = (unsigned long)va_arg(ap, unsigned int);
					//else
					//	arg = va_arg(ap, unsigned long long);
				
					/* AU1 (PS1-A01-ERR-002): 32 bits dão 11 casas octais (x de 10 a 0); o x herdado ia até 21 e
					 * deslocava 63 bits, o que é indefinido no C (o %o de 8 saía 400000000010) */
					for(x=10;x>=0;x--)
					{
						y = arg >> (x * 3);
						y &= 0x7;
						
						if(y>=1)
							empty_digit = 0;
						
						if(empty_digit == 0 || x == 0)
							put_in_string(string, ssz, y + '0', string_pos++);	
					}
				
					directive_coming = 0;
				break;
				case '@': // Binary
					empty_digit = 1;
					
					//if(argsize < SPRINTF_SIZE_LONG_LONG)
					arg = (unsigned long)va_arg(ap, unsigned int);
					//else
					//	arg = va_arg(ap, unsigned long long);
				
					calculate_real_padding_bin();
					write_padding();

					for(x=31;x>=0;x--)
					{
						y = (arg >> x);
						y &= 1;
						
						if(y>=1)
							empty_digit = 0;
						
						if(empty_digit == 0 || x == 0)
							put_in_string(string, ssz, y + '0', string_pos++);	
					}
				
					write_neg_padding();
				
					directive_coming = 0;
				break;

/* ALLOW_FLOAT purged for Zero FPU */

				case 'n': // Number of characters written
					*(va_arg(ap,unsigned int*)) = string_pos;
					
					directive_coming = 0;
				break;
			//	default
			}
		}
		else
		{
			if(fmt[fmt_pos] == '%')
			{
				directive_coming = 1;
				flags = 0;
				argsize = 2;
				pad_quantity = 0;
				zero_flag_imp = 0;
			}
			else
				put_in_string(string, ssz, fmt[fmt_pos], string_pos++);
		}	
	}
	/* o terminador fica dentro do buffer: quando o texto é cortado, o string_pos conta o comprimento que o texto teria
	 * (o retorno do C99), e gravar em string[string_pos] escrevia o zero além do fim (achado C1 da revisão da bancada,
	 * 13/11/2026); com size 0 nada é gravado */
	if (size)
		string[(unsigned int)string_pos < size - 1 ? (unsigned int)string_pos : size - 1] = 0;
	return string_pos;
}

int vsprintf(char *string, const char *fmt, va_list ap)
{
	return vsnprintf(string, 0xffffffff, fmt, ap);
}

int sprintf(char *string, const char *fmt, ...)
{
	int r;

	va_list ap;

	va_start(ap, fmt);

	r = vsprintf(string, fmt, ap);
	
	va_end(ap);
	
	return r;
}

int snprintf(char *string, unsigned int size, const char *fmt, ...)
{
	int r;

	va_list ap;

	va_start(ap, fmt);

	r = vsnprintf(string, size, fmt, ap);
	
	va_end(ap);
	
	return r;
}
