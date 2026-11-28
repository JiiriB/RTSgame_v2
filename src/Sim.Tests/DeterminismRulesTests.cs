using System;
using System.Collections.Generic;
using System.Reflection;
using Xunit;

namespace Rts.Sim.Tests
{
    /// <summary>
    /// Automatická kontrola pravidel determinismu z CLAUDE.md (sekce 1)
    /// nad přeloženou knihovnou simulace pomocí reflexe.
    /// </summary>
    public class DeterminismRulesTests
    {
        /// <summary>Typy desetinných čísel s plovoucí čárkou, které simulace nesmí používat.</summary>
        private static readonly Type[] ForbiddenFloatTypes = { typeof(float), typeof(double), typeof(Half) };

        /// <summary>
        /// Ověřuje, že žádný typ v Rts.Sim nepoužívá float/double/Half
        /// v polích, vlastnostech, parametrech, návratových hodnotách
        /// ani v lokálních proměnných metod.
        ///
        /// Proč je to důležité: výsledek operací s plovoucí čárkou se může lišit
        /// mezi CPU a verzemi runtime → desync v multiplayeru. Jeden nenápadný
        /// <c>float</c> se při review snadno přehlédne, test ho najde vždy.
        ///
        /// Omezení: reflexe nevidí mezivýsledky na zásobníku IL (např. výraz
        /// <c>(int)(a * 0.5)</c> bez proměnné). Proto zůstává pravidlo platné
        /// i pro review kódu – test je síť, ne úplný důkaz.
        /// </summary>
        [Fact]
        public void SimAssembly_DoesNotUseFloatingPoint()
        {
            const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic
                | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

            var violations = new List<string>();

            foreach (Type type in typeof(SimAssembly).Assembly.GetTypes())
            {
                foreach (FieldInfo field in type.GetFields(All))
                {
                    Check(field.FieldType, $"{type.FullName}.{field.Name} (pole)", violations);
                }

                foreach (PropertyInfo property in type.GetProperties(All))
                {
                    Check(property.PropertyType, $"{type.FullName}.{property.Name} (vlastnost)", violations);
                }

                var methods = new List<MethodBase>();
                methods.AddRange(type.GetMethods(All));
                methods.AddRange(type.GetConstructors(All));

                foreach (MethodBase method in methods)
                {
                    string name = $"{type.FullName}.{method.Name}";

                    if (method is MethodInfo info)
                    {
                        Check(info.ReturnType, $"{name} (návratová hodnota)", violations);
                    }

                    foreach (ParameterInfo parameter in method.GetParameters())
                    {
                        Check(parameter.ParameterType, $"{name} (parametr {parameter.Name})", violations);
                    }

                    MethodBody? body = method.GetMethodBody();
                    if (body != null)
                    {
                        foreach (LocalVariableInfo local in body.LocalVariables)
                        {
                            Check(local.LocalType, $"{name} (lokální proměnná #{local.LocalIndex})", violations);
                        }
                    }
                }
            }

            Assert.True(violations.Count == 0, "Plovoucí čárka v simulaci:\n" + string.Join("\n", violations));
        }

        /// <summary>
        /// Zaznamená porušení, pokud je typ (nebo typ prvku pole / ukazatele / reference)
        /// zakázaný.
        /// </summary>
        private static void Check(Type type, string location, List<string> violations)
        {
            Type current = type;
            while (current.HasElementType)
            {
                current = current.GetElementType()!;
            }

            if (Array.IndexOf(ForbiddenFloatTypes, current) >= 0)
            {
                violations.Add(location + ": " + type.Name);
            }
        }
    }
}
