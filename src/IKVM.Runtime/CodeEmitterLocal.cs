/*
  Copyright (C) 2002-2012 Jeroen Frijters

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
#if IMPORTER
using IKVM.Reflection.Emit;
#else
using System.Reflection.Emit;
#endif

namespace IKVM.Runtime
{

    /// <summary>
    /// A local of a method that a code emitter writes. The emitter makes it as a <see cref="CodeEmitterLocal{TClrType}"/>,
    /// which has the type.
    /// </summary>
    abstract class CodeEmitterLocal
	{

		/// <summary>
		/// Gets the name of the local in the debugging symbols, or <c>null</c>.
		/// </summary>
		internal string Name { get; private set; }

		/// <summary>
		/// Gets or sets the local of the <see cref="ILGenerator"/> that the code is written to, once it is declared there.
		/// </summary>
		internal LocalBuilder Builder { get; set; }

		internal void SetLocalSymInfo(string name)
		{
			Name = name;
		}

    }

}
