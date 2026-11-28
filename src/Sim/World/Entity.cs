using System;
using System.IO;
using Rts.Sim.Core;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Jedna herní entita (zatím jen jednotka). Drží VŠECHNA data entity
    /// jako čisté hodnoty – žádné odkazy na jiné objekty, žádné delegáty.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Settery jsou <c>internal</c>: měnit stav smí jen kód simulace
    /// (systémy a Commandy ve stejném sestavení). Prezentace (Godot) i testy
    /// vidí jen gettery – pravidlo „prezentace stav jen čte“ (CLAUDE.md, sekce 2)
    /// tak hlídá překladač.
    /// </para>
    /// <para>
    /// Zatím je to jednoduchá třída s poli. S přibývajícími mechanikami
    /// (souboj, těžba, stavba) se data rozdělí do komponent (entity-component).
    /// Pravidla zůstanou stejná: každé nové pole se musí přidat do
    /// <see cref="AddToHash"/>, <see cref="WriteTo"/> a <see cref="ReadFrom"/>.
    /// </para>
    /// </remarks>
    public sealed class Entity
    {
        /// <summary>Jedinečné ID entity. Po vytvoření se nemění.</summary>
        public EntityId Id { get; }

        /// <summary>
        /// Hráč, kterému entita patří. Settery jsou interní – vlastník se
        /// změní např. při odchodu hráče z týmové hry (převod jednotek).
        /// </summary>
        public int OwnerId { get; internal set; }

        /// <summary>Pozice na mapě v dlaždicích (fixed-point).</summary>
        public FixVec2 Position { get; internal set; }

        /// <summary>Rychlost pohybu v dlaždicích za krok simulace. Nezáporná.</summary>
        public Fix MoveSpeed { get; internal set; }

        /// <summary>True, pokud se entita právě pohybuje k <see cref="MoveTarget"/>.</summary>
        public bool HasMoveTarget { get; internal set; }

        /// <summary>
        /// Cíl pohybu. Platný jen když <see cref="HasMoveTarget"/> je true;
        /// jinak je to <see cref="FixVec2.Zero"/>, aby hash nezávisel
        /// na „zbytku“ starého cíle.
        /// </summary>
        public FixVec2 MoveTarget { get; internal set; }

        /// <summary>Vytvoří entitu. Volá jen <see cref="World"/> (vytvoření, načtení).</summary>
        internal Entity(EntityId id, int ownerId, FixVec2 position, Fix moveSpeed)
        {
            Id = id;
            OwnerId = ownerId;
            Position = position;
            MoveSpeed = moveSpeed;
        }

        /// <summary>Nastaví nový cíl pohybu.</summary>
        internal void SetMoveTarget(FixVec2 target)
        {
            HasMoveTarget = true;
            MoveTarget = target;
        }

        /// <summary>Zruší cíl pohybu – entita zůstane stát.</summary>
        internal void ClearMoveTarget()
        {
            HasMoveTarget = false;
            MoveTarget = FixVec2.Zero;
        }

        /// <summary>
        /// Přidá všechna data entity do hashe stavu.
        /// </summary>
        /// <remarks>
        /// DETERMINISMUS: pořadí polí je pevné. Zapomenuté pole = desync,
        /// který hash neodhalí – proto stejné pořadí jako v <see cref="WriteTo"/>.
        /// </remarks>
        internal void AddToHash(ref StateHasher hasher)
        {
            hasher.Add(Id);
            hasher.Add(OwnerId);
            hasher.Add(Position);
            hasher.Add(MoveSpeed);
            hasher.Add(HasMoveTarget);
            hasher.Add(MoveTarget);
        }

        /// <summary>Zapíše entitu do snapshotu (binárně, little-endian).</summary>
        internal void WriteTo(BinaryWriter writer)
        {
            writer.Write(Id.Value);
            writer.Write(OwnerId);
            writer.Write(Position.X.Raw);
            writer.Write(Position.Y.Raw);
            writer.Write(MoveSpeed.Raw);
            writer.Write(HasMoveTarget);
            writer.Write(MoveTarget.X.Raw);
            writer.Write(MoveTarget.Y.Raw);
        }

        /// <summary>
        /// Načte entitu ze snapshotu – přesný opak <see cref="WriteTo"/>.
        /// </summary>
        /// <exception cref="InvalidDataException">Při neplatných datech.</exception>
        internal static Entity ReadFrom(BinaryReader reader)
        {
            var id = new EntityId(reader.ReadInt32());
            int ownerId = reader.ReadInt32();
            var position = new FixVec2(Fix.FromRaw(reader.ReadInt64()), Fix.FromRaw(reader.ReadInt64()));
            Fix moveSpeed = Fix.FromRaw(reader.ReadInt64());
            bool hasMoveTarget = reader.ReadBoolean();
            var moveTarget = new FixVec2(Fix.FromRaw(reader.ReadInt64()), Fix.FromRaw(reader.ReadInt64()));

            if (!id.IsValid || moveSpeed < Fix.Zero)
            {
                throw new InvalidDataException("Snapshot obsahuje neplatnou entitu " + id + ".");
            }

            var entity = new Entity(id, ownerId, position, moveSpeed);
            if (hasMoveTarget)
            {
                entity.SetMoveTarget(moveTarget);
            }

            return entity;
        }
    }
}
