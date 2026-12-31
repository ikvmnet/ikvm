/*
  Copyright (C) 2002-2010 Jeroen Frijters

  This software is provided 'as-is', without any express or implied
  warranty.  In no event will the authors be held liable for any damages
  arising from the use of this software.

  Permission is granted to anyone to use this software for any purpose,
  including commercial applications, and to alter it and redistribute it
  freely, subject to the following restrictions:

  1. The origin of this software must not be misrepresented; you must not
     claim that you wrote the original software. If you use this software
     in a product, an acknowledgment in the product documentation would be
     appreciated but is not required.
  2. Altered source versions must be plainly marked as such, and must not be
     misrepresented as being the original software.
  3. This notice may not be removed or altered from any source distribution.

  Jeroen Frijters
  jeroen@frijters.net
  
*/

using IKVM.CoreLib.Verification;

namespace IKVM.Runtime
{

    sealed class LocalVar<TJvmType>
        where TJvmType : class
	{

		internal bool isArg;
		internal int local;
		internal VerificationType<TJvmType> type;
		internal CodeEmitterLocal builder;

		/// <summary>
		/// The name in the variable's entry of the local variable table. Like the rest of the entry, it is set only
		/// when debugging symbols are emitted.
		/// </summary>
		internal string name;

		/// <summary>
		/// The offset of the first instruction that the entry covers.
		/// </summary>
		internal int start_pc;

		/// <summary>
		/// The offset after the last instruction that the entry covers.
		/// </summary>
		internal int end_pc;

	}

}
