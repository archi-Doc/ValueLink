// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Arc.Visceral;
using Microsoft.CodeAnalysis;
using Tinyhand.Generator;
using TinyhandGenerator;

#pragma warning disable SA1202 // Elements should be ordered by access
#pragma warning disable SA1204 // Static elements should appear before instance elements
#pragma warning disable SA1401 // Fields should be private
#pragma warning disable SA1602 // Enumeration items should be documented

namespace ValueLink.Generator;

public enum DeclarationCondition
{
    NotDeclared, // Not declared
    ImplicitlyDeclared, // declared (implicitly)
    ExplicitlyDeclared, // declared (explicitly interface)
}

[Flags]
public enum ValueLinkObjectFlag
{
    Configured = 1 << 0,
    RelationConfigured = 1 << 1,
    Checked = 1 << 2,

    // Link object
    HasNotify = 1 << 11, // Has AutoNotify
    CanCreateInstance = 1 << 12, // Can create an instance
    GenerateINotifyPropertyChanged = 1 << 13, // Generate INotifyPropertyChanged
    GenerateSetProperty = 1 << 14, // Generate SetProperty()
    TinyhandObject = 1 << 15, // Has TinyhandObjectAttribute
    HasLinkAttribute = 1 << 16, // Has LinkAttribute
    HasPrimaryLink = 1 << 17, // Has primary link
    HasUniqueLink = 1 << 18, // Has unique link
    StructuralEnabled = 1 << 19, // Structural
    IntegralityEnabled = 1 << 20, // Integrality
    AddSerializableSemaphore = 1 << 21,
    AddReadCommittedSemaphore = 1 << 22,
    AddRepeatableReadSemaphore = 1 << 23,
    AddGoshujinProperty = 1 << 24,
    EquatableObject = 1 << 25, // Has IEquatableObject
    AddValueProperty = 1 << 26, // AddValue property
    HasKeyOrMemberNameAsKey = 1 << 27, // Has KeyAttribute or MemberNameAsKeyAttribute
    NoDefaultConstructor = 1 << 28, // No default constructor
    DerivedFromStoragePoint = 1 << 29, // Derived from StoragePoint<TData>
}

/// <summary>
/// Models a ValueLink type or member and emits its generated implementation.
/// </summary>
public class ValueLinkObject : VisceralObjectBase<ValueLinkObject>
{
    public ValueLinkObject()
    {
    }

    public new ValueLinkBody Body => (ValueLinkBody)((VisceralObjectBase<ValueLinkObject>)this).Body;

    public ValueLinkObjectFlag ObjectFlag { get; private set; }

    public ValueLinkObjectAttributeMock? ObjectAttribute { get; private set; }

    public TinyhandObjectAttributeMock? TinyhandAttribute { get; private set; }

    public InterfaceImplementation ITinyhandCustomJournalImplementation { get; private set; }

    public KeyAttributeMock? KeyAttribute { get; private set; }

    public bool IsGetterOnlyProperty => this.KeyAttribute?.PropertyAccessibility == PropertyAccessibility.GetterOnly;

    public DeclarationCondition PropertyChangedDeclaration { get; private set; }

    public List<Linkage>? Links { get; private set; } = null;

    public List<Member>? Members { get; private set; } = null;

    public Linkage? PrimaryLink { get; private set; }

    public Linkage? UniqueLink { get; private set; }

    public int NumberOfValidLinks { get; private set; }

    public bool IsAbstractOrInterface => this.Kind == VisceralObjectKind.Interface || (this.symbol is INamedTypeSymbol nts && nts.IsAbstract);

    public List<ValueLinkObject>? Children { get; private set; } // The opposite of ContainingObject

    public List<ValueLinkObject>? ConstructedObjects { get; private set; } // The opposite of ConstructedFrom

    public VisceralIdentifier Identifier { get; private set; } = VisceralIdentifier.Default;

    public bool IsPartialGoshujin { get; private set; }

    public string GoshujinInstanceIdentifier = string.Empty;

    // public string GoshujinLockIdentifier = string.Empty;

    public string GoshujinFullName = string.Empty;

    public string SerializeIndexIdentifier = string.Empty;

    public string? IValueLinkObjectInternal;

    public string? ValueLinkInternalHelper;

    public string? IRepeatableReadObject;

    public string? IsolationGoshujin;

    public string? SerializableGoshujin;

    public ValueLinkObject? TargetDataObject { get; private set; }

    internal Automata<ValueLinkObject, Linkage>? DeserializeChainAutomata { get; private set; }

    public Arc.Visceral.NullableAnnotation NullableAnnotationIfReferenceType
    {
        get
        {
            if (this.TypeObject?.Kind.IsReferenceType() == true)
            {
                if (this.symbol is IFieldSymbol fs)
                {
                    return (Arc.Visceral.NullableAnnotation)fs.NullableAnnotation;
                }
                else if (this.symbol is IPropertySymbol ps)
                {
                    return (Arc.Visceral.NullableAnnotation)ps.NullableAnnotation;
                }
            }

            return Arc.Visceral.NullableAnnotation.None;
        }
    }

    public string QuestionMarkIfReferenceType
    {
        get
        {
            if (this.Kind.IsReferenceType())
            {
                return "?";
            }
            else
            {
                return string.Empty;
            }
        }
    }

    public void Configure()
    {
        if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.Configured))
        {
            return;
        }

        this.ObjectFlag |= ValueLinkObjectFlag.Configured;

        // Open generic type is not supported.
        /*var genericsType = this.Generics_Kind;
        if (genericsType == VisceralGenericsKind.OpenGeneric)
        {
            return;
        }*/

        foreach (var attribute in this.AllAttributes)
        {
            if (attribute.FullName == ValueLinkObjectAttributeMock.FullName)
            {// ValueLinkObjectAttribute
                this.Location = attribute.Location;
                try
                {
                    this.ObjectAttribute = ValueLinkObjectAttributeMock.FromArray(attribute.ConstructorArguments, attribute.NamedArguments);

                    // Goshujin Class / Instance
                    this.ObjectAttribute.GoshujinClassName = (this.ObjectAttribute.GoshujinClassName != string.Empty) ? this.ObjectAttribute.GoshujinClassName : ValueLinkBody.DefaultGoshujinClass;
                    this.ObjectAttribute.GoshujinPropertyName = (this.ObjectAttribute.GoshujinPropertyName != string.Empty) ? this.ObjectAttribute.GoshujinPropertyName : ValueLinkBody.DefaultGoshujinInstance;
                    this.ObjectAttribute.PropertyChangedEventName = (this.ObjectAttribute.PropertyChangedEventName != string.Empty) ? this.ObjectAttribute.PropertyChangedEventName : ValueLinkBody.ExplicitPropertyChanged;
                }
                catch (InvalidCastException)
                {
                    this.Body.ReportDiagnostic(ValueLinkBody.Error_AttributePropertyError, attribute.Location);
                }
            }
            else if (attribute.FullName == LinkAttributeMock.FullName)
            {// Linkage
                var linkage = Linkage.Create(this, attribute);
                if (linkage == null)
                {
                    continue;
                }

                this.ObjectFlag |= ValueLinkObjectFlag.HasLinkAttribute;
                if (linkage.AddValue)
                {
                    this.ObjectFlag |= ValueLinkObjectFlag.AddValueProperty;
                }

                if (this.ContainingObject is { } parent)
                {// Add to parent's list
                    if (parent.Links == null)
                    {
                        parent.Links = new();
                    }

                    if (linkage.Target != null && parent.Links.FirstOrDefault(x => x.Target == linkage.Target) is { } mainLink)
                    {
                        // Multiple linkages.
                        linkage.MainLink = mainLink;
                        linkage.ValueName = mainLink.ValueName;
                    }

                    parent.Links.Add(linkage);
                }
            }
            else if (attribute.FullName == TinyhandObjectAttributeMock.FullName)
            {// TinyhandObjectAttribute
                try
                {
                    this.TinyhandAttribute = TinyhandObjectAttributeMock.FromArray(attribute.ConstructorArguments, attribute.NamedArguments);
                }
                catch (InvalidCastException)
                {
                    this.Body.ReportDiagnostic(ValueLinkBody.Error_AttributePropertyError, attribute.Location);
                }

                this.ObjectFlag |= ValueLinkObjectFlag.TinyhandObject;
                if (this.TinyhandAttribute?.Structural == true)
                {
                    this.ObjectFlag |= ValueLinkObjectFlag.StructuralEnabled;
                }
            }
            else if (attribute.FullName == TinyhandUnionAttributeMock.FullName)
            {
                this.ObjectFlag |= ValueLinkObjectFlag.TinyhandObject;
            }
            else if (attribute.FullName == KeyAttributeMock.FullName)
            {// KeyAttribute
                try
                {
                    this.KeyAttribute = KeyAttributeMock.FromArray(attribute.ConstructorArguments, attribute.NamedArguments);
                }
                catch (InvalidCastException)
                {
                    this.Body.ReportDiagnostic(ValueLinkBody.Error_AttributePropertyError, attribute.Location);
                }
            }
        }

        if (this.ObjectAttribute != null)
        {// ValueLinkObject
            if (this.ObjectAttribute.Isolation == IsolationLevel.Serializable)
            {// Serializable
                this.ObjectFlag |= ValueLinkObjectFlag.AddSerializableSemaphore;
                this.ObjectFlag |= ValueLinkObjectFlag.AddGoshujinProperty;
            }
            else if (this.ObjectAttribute.Isolation == IsolationLevel.ReadCommitted)
            {// Read committed
                this.ObjectFlag |= ValueLinkObjectFlag.AddReadCommittedSemaphore;
                this.ObjectFlag |= ValueLinkObjectFlag.AddGoshujinProperty;
            }
            else if (this.ObjectAttribute.Isolation == IsolationLevel.RepeatableRead)
            {// Repeatable reads
                this.ObjectFlag |= ValueLinkObjectFlag.AddRepeatableReadSemaphore;
                this.ObjectFlag |= ValueLinkObjectFlag.AddGoshujinProperty;
            }
            else
            {// None
                this.ObjectFlag |= ValueLinkObjectFlag.AddGoshujinProperty;
            }

            if (this.ObjectAttribute.Integrality)
            { // Integrality
                this.ObjectFlag |= ValueLinkObjectFlag.IntegralityEnabled;
            }

            this.ConfigureObject();
        }
    }

    private void ConfigureObject()
    {
        // Used keywords
        this.Identifier = new VisceralIdentifier(ValueLinkBody.GeneratedIdentifierName); // Don't forget CrossLink!
        foreach (var x in this.AllMembers)
        {
            this.Identifier.Add(x.SimpleName);
        }

        // Members: Property / Field / Constructor
        foreach (var x in this.AllMembers)
        {
            var flag = false;
            if (x.Kind == VisceralObjectKind.Property || x.Kind == VisceralObjectKind.Field)
            {
                flag = true;
            }
            else if (x.Kind == VisceralObjectKind.Method && x.Method_IsConstructor)
            {
                flag = true;
            }

            if (flag && x.TypeObject != null && !x.IsStatic && x.ContainingObject == this)
            { // Valid TypeObject && not static
                x.TypeObject.Configure();
                x.Configure();
            }
        }

        if (this.Links != null)
        {
            foreach (var x in this.Links)
            {
                if (x.AutoNotify)
                {
                    this.ObjectFlag |= ValueLinkObjectFlag.HasNotify;
                }
            }
        }

        if (this.AllInterfaces.Any(x => x == "System.ComponentModel.INotifyPropertyChanged"))
        {// INotifyPropertyChanged implemented
            if (this.symbol is INamedTypeSymbol nts && nts.Interfaces.Any(x => x.Name == "INotifyPropertyChanged" && x.ContainingNamespace.ToDisplayString() == "System.ComponentModel"))
            {// INotifyPropertyChanged is directly implemented.
                this.PropertyChangedDeclaration = DeclarationCondition.ExplicitlyDeclared;
            }
            else
            {// Inherited from the parent's class.
                this.PropertyChangedDeclaration = DeclarationCondition.NotDeclared; // INotifyPropertyChanged
                this.Body.AddDiagnostic(ValueLinkBody.Warning_PropertyChanged, this.Location, this.SimpleName);
            }
        }
        else if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.HasNotify))
        {// Generate INotifyPropertyChanged
            this.ObjectFlag |= ValueLinkObjectFlag.GenerateINotifyPropertyChanged;
            this.PropertyChangedDeclaration = DeclarationCondition.ImplicitlyDeclared;
        }

        if (this.ObjectAttribute?.Isolation != IsolationLevel.ReadCommitted &&
            this.AllInterfaces.Any(x => x == "Tinyhand.IEquatableObject"))
        {
            this.ObjectFlag |= ValueLinkObjectFlag.EquatableObject;
        }

        if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.GenerateINotifyPropertyChanged))
        {
            if (!this.Has_SetProperty())
            {
                this.ObjectFlag |= ValueLinkObjectFlag.GenerateSetProperty;
            }
        }

        if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.TinyhandObject))
        {// TinyhandObject
            this.SerializeIndexIdentifier = this.Identifier.GetIdentifier();
        }
    }

    public bool Has_SetProperty()
    {
        foreach (var x in this.GetMembers(VisceralTarget.Method).Where(x => x.SimpleName == "SetProperty"))
        {
            var p = x.Method_Parameters;
            if (p.Length != 3)
            {
                continue;
            }

            if (p[0] == p[1] && p[2] == "string")
            {
                return true;
            }
        }

        return false;
    }

    public void ConfigureRelation()
    {// Create an object tree.
        if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.RelationConfigured))
        {
            return;
        }

        this.ObjectFlag |= ValueLinkObjectFlag.RelationConfigured;

        if (!this.Kind.IsType())
        {// Not type
            return;
        }

        var cf = this.OriginalDefinition;
        if (cf == null)
        {
            return;
        }
        else if (cf != this)
        {
            cf.ConfigureRelation();
        }

        if (cf.ContainingObject == null)
        {// Root object
            List<ValueLinkObject>? list;
            if (!this.Body.Namespaces.TryGetValue(this.Namespace, out list))
            {// Create a new namespace.
                list = new();
                this.Body.Namespaces[this.Namespace] = list;
            }

            if (!list.Contains(cf))
            {
                list.Add(cf);
            }
        }
        else
        {// Child object
            var parent = cf.ContainingObject;
            parent.ConfigureRelation();
            if (parent.Children == null)
            {
                parent.Children = new();
            }

            if (!parent.Children.Contains(cf))
            {
                parent.Children.Add(cf);
            }
        }

        if (cf.ConstructedObjects == null)
        {
            cf.ConstructedObjects = new();
        }

        if (!cf.ConstructedObjects.Contains(this))
        {
            cf.ConstructedObjects.Add(this);
        }
    }

    public void CheckObject()
    {
        if (!this.IsAbstractOrInterface)
        {
            this.ObjectFlag |= ValueLinkObjectFlag.CanCreateInstance;
        }

        if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.CanCreateInstance))
        {// Type which can create an instance
            if (this.GetMembers(VisceralTarget.Method).Any(a => a.ContainingObject == this && a.Method_IsConstructor && a.Method_Parameters.Length == 0) != true)
            {// No default constructor
                this.ObjectFlag |= ValueLinkObjectFlag.NoDefaultConstructor;
            }

            // partial class required.
            if (!this.IsPartial)
            {
                this.Body.ReportDiagnostic(ValueLinkBody.Error_NotPartial, this.Location, this.FullName);
            }

            // Parent class also needs to be a partial class.
            var parent = this.ContainingObject;
            while (parent != null)
            {
                if (!parent.IsPartial)
                {
                    this.Body.ReportDiagnostic(ValueLinkBody.Error_NotPartialParent, parent.Location, parent.FullName);
                }

                parent = parent.ContainingObject;
            }

            if (this.ObjectAttribute?.Isolation == IsolationLevel.RepeatableRead &&
                this.TinyhandAttribute is null)
            {// Default constructor is required
                if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.NoDefaultConstructor))
                {
                    this.Body.ReportDiagnostic(ValueLinkBody.Error_NoDefaultConstructor, this.Location, this.FullName);
                }
            }
        }

        // Check base class.
        var baseObject = this.BaseObject;
        while (baseObject != null)
        {
            if (baseObject.ObjectAttribute != null)
            {
                this.Body.ReportDiagnostic(ValueLinkBody.Error_DerivedClass, this.Location, this.FullName, baseObject.FullName);
                return;
            }

            baseObject = baseObject.BaseObject;
        }

        if (this.ObjectAttribute?.Isolation == IsolationLevel.ReadCommitted)
        {// Read committed
            this.TargetDataObject = this.AllInterfaceObjects.FirstOrDefault(x => x.OriginalDefinition?.FullName == ValueLinkBody.IDataLocker)?.Generics_Arguments[0];

            if (this.TargetDataObject is null)
            {
                this.Body.ReportDiagnostic(ValueLinkBody.Error_ReadCommitted, this.Location);
                return;
            }
            else if (this.IsDerivedFrom(ValueLinkBody.StoragePoint))
            {
                this.ObjectFlag |= ValueLinkObjectFlag.DerivedFromStoragePoint;
                this.ObjectFlag |= ValueLinkObjectFlag.StructuralEnabled; // Enable Structual to ensure StoragePoint works correctly.
            }
        }

        // ITinyhandCustomJournalImplementation
        this.ITinyhandCustomJournalImplementation = this.GetInterfaceImplementation(TinyhandBody.ITinyhandCustomJournal);

        // Check Goshujin Class / Instance
        // this.CheckKeyword(this.ObjectAttribute!.GoshujinClassName, this.Location);
        if (this.Identifier.Contains(this.ObjectAttribute!.GoshujinPropertyName))
        {
            if (this.AllMembers.FirstOrDefault(x => x.SimpleName == this.ObjectAttribute!.GoshujinPropertyName) is { } obj)
            {
                if (obj.IsPartialProperty)
                {// partial GoshujinClass? Goshujin { get; set; }
                    this.IsPartialGoshujin = true;
                }
                else
                {
                    this.CheckKeyword(this.ObjectAttribute!.GoshujinPropertyName, this.Location);
                }
            }
        }

        this.GoshujinInstanceIdentifier = this.Identifier.GetIdentifier();
        this.GoshujinFullName = this.FullName + "." + this.ObjectAttribute!.GoshujinClassName;

        // Check Links.
        this.NumberOfValidLinks = 0;
        if (this.Links != null)
        {
            foreach (var x in this.Links)
            {
                if (x.Target != null)
                {
                    x.Target.CheckMember(this);
                }

                var result = true;
                if (x.AddValue && x.MainLink == null && !x.LinkedObject.IsPartialProperty)
                {
                    result = this.CheckKeyword(x.ValueName, x.Location);
                }

                if (x.IsValidLink && result)
                {
                    this.CheckKeyword(x.LinkName, x.Location);
                    this.CheckKeyword(x.ChainName, x.Location);
                    this.NumberOfValidLinks++;
                }

                // Check
                if (x.Target == null)
                {
                    if (x.RequiresTarget)
                    {
                        this.Body.AddDiagnostic(ValueLinkBody.Error_NoLinkTarget, x.Location);
                    }

                    if (x.AutoNotify)
                    {
                        this.Body.AddDiagnostic(ValueLinkBody.Error_NoNotifyTarget, x.Location);
                    }
                }

                // Shared chain
                if (x.UnsafeTargetChain)
                {
                    if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.TinyhandObject))
                    {// Shared nodes would be serialized as duplicate chains and objects.
                        this.Body.AddDiagnostic(ValueLinkBody.Error_SharedChainTinyhand, x.Location);
                    }

                    var linkage = this.Links.FirstOrDefault(y => !y.UnsafeTargetChain && y.ChainName == x.ChainName);
                    if (linkage is null)
                    {// No chain
                        this.Body.AddDiagnostic(ValueLinkBody.Error_NoChain, x.Location);
                    }
                    else if (linkage.TypeObject != x.TypeObject)
                    {// Types do not match
                        this.Body.AddDiagnostic(ValueLinkBody.Error_InconsistentType, x.Location);
                    }
                    else
                    {
                        x.SetChainType(linkage.Type);
                    }
                }
            }
        }

        if (this.Links != null)
        {
            // Primary link
            this.PrimaryLink = this.Links.FirstOrDefault(x => x.Primary);
            if (this.PrimaryLink != null)
            {// Has primary link.
                this.ObjectFlag |= ValueLinkObjectFlag.HasPrimaryLink;
            }
            else if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.TinyhandObject))
            {// No primary link
                if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.StructuralEnabled))
                {
                    this.Body.AddDiagnostic(ValueLinkBody.Error_NoPrimaryLink, this.Location);
                }
                else
                {
                    this.Body.AddDiagnostic(ValueLinkBody.Warning_NoPrimaryLink, this.Location);
                }
            }

            // Unique link
            this.UniqueLink = this.Links.FirstOrDefault(x => x.Unique);
            if (this.UniqueLink is not null)
            {// Has unique link.
                this.ObjectFlag |= ValueLinkObjectFlag.HasUniqueLink;
            }

            if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.StructuralEnabled))
            {// Required
                if (this.UniqueLink is null/* || !this.UniqueLink.Type.IsLocatable()*/)
                {
                    this.Body.AddDiagnostic(ValueLinkBody.Error_NoUniqueLink2, this.Location);
                    return;
                }
            }
        }

        // Check isolation
        if (this.ObjectAttribute?.Isolation == IsolationLevel.RepeatableRead)
        {
            if (!this.IsRecord)
            {
                this.Body.AddDiagnostic(ValueLinkBody.Error_MustBeRecord, this.Location);
                return;
            }
            else if (!this.ObjectFlag.HasFlag(ValueLinkObjectFlag.HasUniqueLink))
            {
                this.Body.AddDiagnostic(ValueLinkBody.Error_NoUniqueLink, this.Location);
                return;
            }

            if (this.Links != null)
            {
                foreach (var x in this.Links)
                {
                    x.SetRepeatableRead();
                }
            }

            // Prepare members
            var journaling = this.ObjectFlag.HasFlag(ValueLinkObjectFlag.StructuralEnabled);
            foreach (var x in this.GetMembers(VisceralTarget.Field | VisceralTarget.Property))
            {
                /*if (x.Field_Accessibility == Accessibility.Public ||
                    x.TypeObject == null || !JournalShared.IsSupportedPrimitive(x.TypeObject) ||
                    x.AllAttributes.Any(y => y.FullName == "Tinyhand.IgnoreMemberAttribute"))
                {// private or protected + supported primitive + not IgnoreMember
                    continue;
                }*/

                if (x.TypeObject == null ||
                    x.AllAttributes.Any(y => y.FullName == "Tinyhand.IgnoreMemberAttribute"))
                {
                    continue;
                }
                else if (!x.IsSerializable || x.IsReadOnly || x.IsStatic || x.IsInitOnly)
                {// Not serializable, or not an instance member the writer can assign.
                    continue;
                }

                if (x.Kind == VisceralObjectKind.Field)
                {
                    if (x.Field_IsPrivate && x.ContainingObject != this)
                    {
                        continue;
                    }
                }
                else if (x.Kind == VisceralObjectKind.Property)
                {
                    if (x.Property_IsPrivateSetter && x.ContainingObject != this)
                    {
                        continue;
                    }
                }
                else
                {
                    continue;
                }

                var member = Member.Create(this, x, this.Links.FirstOrDefault(y => y.Target == x), journaling);
                if (member is not null)
                {
                    this.Members ??= new();
                    this.Members.Add(member);
                    foreach (var linkage in this.Links.Where(y => y.Target == x))
                    {
                        linkage.Member = member;
                    }
                }
            }

            // Check keywords
            // this.CheckKeyword2(ValueLinkBody.ReaderStructName, this.Location);
            this.CheckKeyword2(ValueLinkBody.WriterClassName, this.Location);
            this.CheckKeyword2(ValueLinkBody.WriterSemaphoreName, this.Location);
            // this.CheckKeyword2(ValueLinkBody.LockMethodName, this.Location);
            this.CheckKeyword2(ValueLinkBody.TryLockAsyncMethodName, this.Location);
            // this.CheckKeyword2(ValueLinkBody.GetReaderMethodName, this.Location);
        }

        // Check integrality
        if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.IntegralityEnabled))
        {
            if (!this.ObjectFlag.HasFlag(ValueLinkObjectFlag.TinyhandObject))
            {// TinyhandObject
                this.Body.AddDiagnostic(ValueLinkBody.Error_IntegralityTinyhand, this.Location);
            }

            ISymbol? integralityKey = null;
            this.UniqueLink?.TypeObject.GetRawInformation(out integralityKey, out _, out _);
            if (this.UniqueLink is null ||
                this.UniqueLink.TypeObject.Kind != VisceralObjectKind.Struct ||
                integralityKey is not ITypeSymbol { IsUnmanagedType: true })
            {// Keys are copied as raw bytes and must not contain managed references.
                this.Body.AddDiagnostic(ValueLinkBody.Error_IntegralityLink, this.Location);
            }

            if (this.ObjectAttribute is not null)
            {
                if (this.ObjectAttribute.Isolation != IsolationLevel.None &&
                this.ObjectAttribute.Isolation != IsolationLevel.Serializable)
                {// The IsolationLevel must be either 'IsolationLevel.None' or 'IsolationLevel.Serializable'
                    this.Body.AddDiagnostic(ValueLinkBody.Error_IntegralityIsolation, this.Location);
                }
            }
        }
    }

    public void CheckMember(ValueLinkObject parent)
    {
        // Avoid this.TypeObject!
        if (this.TypeObject == null)
        {
            return;
        }

        if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.HasLinkAttribute) &&
            this.ObjectFlag.HasFlag(ValueLinkObjectFlag.AddValueProperty))
        {
            if (!this.IsSerializable || this.IsReadOnly || this.IsInitOnly)
            {// Not serializable
                if (!this.IsPartialProperty)
                {
                    this.Body.AddDiagnostic(ValueLinkBody.Error_ReadonlyMember, this.Location, this.SimpleName);
                }
            }

            if (parent.ObjectFlag.HasFlag(ValueLinkObjectFlag.TinyhandObject))
            {// TinyhandObject
                if (this.AllAttributes.Any(x =>
                x.FullName == "Tinyhand.KeyAttribute" ||
                x.FullName == "Tinyhand.MemberNameAsKeyAttribute"))
                {// Has KeyAttribute or MemberNameAsKeyAttribute
                    this.ObjectFlag |= ValueLinkObjectFlag.HasKeyOrMemberNameAsKey;
                }
                else
                {
                    this.Body.AddDiagnostic(ValueLinkBody.Warning_NoKeyAttribute, this.Location);
                }
            }
        }
    }

    public bool CheckKeyword(string keyword, Location? location = null)
    {
        if (!this.Identifier.Add(keyword))
        {
            this.Body.AddDiagnostic(ValueLinkBody.Error_KeywordUsed, location ?? Location.None, this.SimpleName, keyword);
            return false;
        }

        return true;
    }

    public bool CheckKeyword2(string keyword, Location? location = null)
    {
        if (!this.Identifier.Add(keyword))
        {
            this.Body.AddDiagnostic(ValueLinkBody.Error_KeywordUsed2, location ?? Location.None, keyword);
            return false;
        }

        return true;
    }

    public void Check()
    {
        if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.Checked))
        {
            return;
        }

        if (this.Generics_Kind == VisceralGenericsKind.ClosedGeneric)
        {// Close generic is not necessary.
            return;
        }

        this.ObjectFlag |= ValueLinkObjectFlag.Checked;

        this.Body.DebugAssert(this.ObjectAttribute != null, "this.ObjectAttribute != null");
        this.CheckObject();

        this.PrepareAutomata();
    }

    public void PrepareAutomata()
    {
        if (this.Links == null)
        {
            return;
        }

        this.DeserializeChainAutomata = new(this, GenerateDeserializeChain);
        foreach (var x in this.Links.Where(x => x.IsValidLink && !x.UnsafeTargetChain))
        {
            var ret = this.DeserializeChainAutomata.AddNode(x.ChainName, x);
            if (ret.KeyResized)
            {// Key resized
                this.Body.AddDiagnostic(ValueLinkBody.Warning_StringKeySizeLimit, x.Location, Automata<ValueLinkObject, Linkage>.MaxStringKeySizeInBytes);
            }

            if (ret.Result == AutomataAddNodeResult.KeyCollision)
            {// Key collision
                this.Body.AddDiagnostic(ValueLinkBody.Error_StringKeyConflict, x.Location);
                if (ret.Node != null && ret.Node.Member != null)
                {
                    this.Body.AddDiagnostic(ValueLinkBody.Error_StringKeyConflict, ret.Node.Member.Location);
                }

                continue;
            }
            else if (ret.Result == AutomataAddNodeResult.NullKey)
            {// Null key
                this.Body.AddDiagnostic(ValueLinkBody.Error_StringKeyNull, x.Location);
                continue;
            }
            else if (ret.Node == null)
            {
                continue;
            }
        }
    }

    public void GenerateStoragePointHelper(ScopingStringBuilder ssb)
    {
        var pointName = this.RegionalName;
        if (this.TargetDataObject?.FullName is not { } dataName)
        {
            return;
        }

        if (this.UniqueLink?.TypeObject.FullName is not { } keyName)
        {
            return;
        }

        ssb.AppendLine("/// <summary>Loads the owner, and returns the object of a key without loading its data.</summary>");
        ssb.AppendLine("/// <returns>The object, or <see langword=\"null\"/> if the key does not exist or the owner could not be locked.</returns>");
        ssb.AppendLine($"public static ValueTask<{pointName}?> Find(this CrystalData.StoragePoint<{this.GoshujinFullName}> storagePoint, {keyName} key, CancellationToken cancellationToken = default) => Find(storagePoint, key, ValueLinkSettings.LockTimeout, cancellationToken);");

        ssb.AppendLine("/// <summary>Loads the owner, and returns the object of a key without loading its data.</summary>");
        ssb.AppendLine("/// <returns>The object, or <see langword=\"null\"/> if the key does not exist or the owner could not be locked.</returns>");
        using (var tryLock = ssb.ScopeBrace($"public static async ValueTask<{pointName}?> Find(this CrystalData.StoragePoint<{this.GoshujinFullName}> storagePoint, {keyName} key, TimeSpan timeout, CancellationToken cancellationToken = default)"))
        {
            using (var scope = ssb.ScopeBrace($"using (var scope = await storagePoint.{ValueLinkBody.TryLockMethodName}(AcquisitionMode.GetOnly, timeout, cancellationToken, default).ConfigureAwait(false))"))
            {
                ssb.AppendLine("if (scope.Data is { } g) return g.GetObject(key, AcquisitionMode.GetOnly);");
                ssb.AppendLine("else return default;");
            }
        }

        ssb.AppendLine("/// <summary>Loads the owner, and returns the data of a key without keeping it locked.</summary>");
        ssb.AppendLine("/// <returns>The data, or the default value if the key does not exist, or the wait timed out or was canceled.</returns>");
        ssb.AppendLine($"public static ValueTask<{dataName}?> TryGet(this CrystalData.StoragePoint<{this.GoshujinFullName}> storagePoint, {keyName} key, CancellationToken cancellationToken = default) => TryGet(storagePoint, key, ValueLinkSettings.LockTimeout, cancellationToken);");

        ssb.AppendLine("/// <summary>Loads the owner, and returns the data of a key without keeping it locked.</summary>");
        ssb.AppendLine("/// <returns>The data, or the default value if the key does not exist, or the wait timed out or was canceled.</returns>");
        using (var tryGet = ssb.ScopeBrace($"public static async ValueTask<{dataName}?> TryGet(this CrystalData.StoragePoint<{this.GoshujinFullName}> storagePoint, {keyName} key, TimeSpan timeout, CancellationToken cancellationToken = default)"))
        {
            ssb.AppendLine("var g = await storagePoint.TryGet().ConfigureAwait(false);");
            ssb.AppendLine("if (g is null) return default;");
            ssb.AppendLine("else return await g.TryGet(key, timeout, cancellationToken).ConfigureAwait(false);");
        }

        ssb.AppendLine("/// <summary>Loads or creates the owner, and locks the data of a key, so that you can create or change it.</summary>");
        ssb.AppendLine("/// <returns>A scope, which must be disposed. Check <c>IsValid</c> before you use its data.</returns>");
        ssb.AppendLine($"public static ValueTask<DataScope<{dataName}>> {ValueLinkBody.TryLockMethodName}(this CrystalData.StoragePoint<{this.GoshujinFullName}> storagePoint, {keyName} key, AcquisitionMode acquisitionMode, CancellationToken cancellationToken = default, Func<IStructuralObject, {dataName}>? factory = default) => {ValueLinkBody.TryLockMethodName}(storagePoint, key, acquisitionMode, ValueLinkSettings.LockTimeout, cancellationToken, factory);");

        ssb.AppendLine("/// <summary>Loads or creates the owner, and locks the data of a key, so that you can create or change it.</summary>");
        ssb.AppendLine("/// <returns>A scope, which must be disposed. Check <c>IsValid</c> before you use its data.</returns>");
        using (var tryLock = ssb.ScopeBrace($"public static async ValueTask<DataScope<{dataName}>> {ValueLinkBody.TryLockMethodName}(this CrystalData.StoragePoint<{this.GoshujinFullName}> storagePoint, {keyName} key, AcquisitionMode acquisitionMode, TimeSpan timeout, CancellationToken cancellationToken = default, Func<IStructuralObject, {dataName}>? factory = default)"))
        {
            ssb.AppendLine($"{pointName}? point = default;");
            using (var scope = ssb.ScopeBrace($"using (var scope = await storagePoint.{ValueLinkBody.TryLockMethodName}(AcquisitionMode.GetOrCreate, timeout, cancellationToken, default).ConfigureAwait(false))"))
            {
                ssb.AppendLine("if (scope.Data is { } g) point = g.GetObject(key, acquisitionMode);");
                ssb.AppendLine("else return new(scope.Result);");
            }

            ssb.AppendLine("if (point is null) return new(DataScopeResult.NotFound);");
            ssb.AppendLine($"else return await point.{ValueLinkBody.TryLockMethodName}(AcquisitionMode.GetOrCreate, timeout, cancellationToken, factory).ConfigureAwait(false);");
        }

        ssb.AppendLine("/// <summary>Loads the owner, and deletes the object of a key and its data. Waits while the data is locked.</summary>");
        ssb.AppendLine("/// <returns><c>Deleted</c>, <c>ForceDeleted</c>, or <c>NotFound</c>, or the reason why the owner could not be locked.</returns>");
        ssb.AppendLine($"public static Task<DataScopeResult> Delete(this CrystalData.StoragePoint<{this.GoshujinFullName}> storagePoint, {keyName} key, DateTime forceDeleteAfter = default) => Delete(storagePoint, key, ValueLinkSettings.LockTimeout, default, forceDeleteAfter);");

        ssb.AppendLine("/// <summary>Loads the owner, and deletes the object of a key and its data. Waits while the data is locked.</summary>");
        ssb.AppendLine("/// <returns><c>Deleted</c>, <c>ForceDeleted</c>, or <c>NotFound</c>, or the reason why the owner could not be locked.</returns>");
        using (var tryLock = ssb.ScopeBrace($"public static async Task<DataScopeResult> Delete(this CrystalData.StoragePoint<{this.GoshujinFullName}> storagePoint, {keyName} key, TimeSpan timeout, CancellationToken cancellationToken = default, DateTime forceDeleteAfter = default)"))
        {
            using (var scope = ssb.ScopeBrace($"using (var scope = await storagePoint.{ValueLinkBody.TryLockMethodName}(AcquisitionMode.GetOnly, timeout, cancellationToken, default).ConfigureAwait(false))"))
            {
                ssb.AppendLine("if (scope.Data is { } g) return await g.Delete(key, forceDeleteAfter).ConfigureAwait(false);");
                ssb.AppendLine("else return scope.Result;");
            }
        }

        /*ssb.AppendLine($"public static Task<DataScopeResult> Delete(this CrystalData.StoragePoint<{this.GoshujinFullName}> storagePoint, {keyName} key, DateTime forceDeleteAfter = default, bool writeJournal = true) => Delete(storagePoint, key, ValueLinkSettings.LockTimeout, default, forceDeleteAfter, writeJournal);");

        using (var tryLock = ssb.ScopeBrace($"public static async Task<DataScopeResult> Delete(this CrystalData.StoragePoint<{this.GoshujinFullName}> storagePoint, {keyName} key, TimeSpan timeout, CancellationToken cancellationToken = default, DateTime forceDeleteAfter = default, bool writeJournal = true)"))
        {
            using (var scope = ssb.ScopeBrace($"using (var scope = await storagePoint.{ValueLinkBody.TryLockMethodName}(AcquisitionMode.GetOnly, timeout, cancellationToken).ConfigureAwait(false))"))
            {
                ssb.AppendLine("if (scope.Data is { } g) return await g.Delete(key, forceDeleteAfter, writeJournal).ConfigureAwait(false);");
                ssb.AppendLine("else return scope.Result;");
            }
        }*/
    }

    public static void GenerateDeserializeChain(ValueLinkObject obj, ScopingStringBuilder ssb, object? info, Linkage link)
    {
        if (link.AutoLink)
        {
            ssb.AppendLine($"read{link.ChainName} = true;"); // readflag
        }

        ssb.AppendLine("var len = chainsReader.ReadArrayHeader();");
        ssb.AppendLine($"{ssb.FullObject}.{link.ChainName}.Clear();");
        var prevObject = ssb.FullObject;
        using (var scopeParameter = ssb.ScopeFullObject("x"))
        using (var scopeFor = ssb.ScopeBrace("for (var n = 0; n < len; n++)"))
        {
            ssb.AppendLine("var i = chainsReader.ReadInt32();");
            ssb.AppendLine("if (i >= max) throw new IndexOutOfRangeException();");
            ssb.AppendLine("var x = array[i];");
            obj.Generate_AddLink(ssb, (GeneratorInformation)info!, link, prevObject);
        }
    }

    internal void Generate(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        if (this.ConstructedObjects == null)
        {
            return;
        }

        /*else if (this.IsAbstractOrInterface)
        {
            return;
        }-*/

        string interfaceString = string.Empty;
        if (this.ObjectAttribute is not null)
        {
            this.IValueLinkObjectInternal = $"{ValueLinkBody.IValueLinkObjectInternal}<{this.LocalName}.{this.ObjectAttribute.GoshujinClassName}, {this.LocalName}>";
            interfaceString = " : " + this.IValueLinkObjectInternal;

            this.ValueLinkInternalHelper = $"{ValueLinkBody.ValueLinkInternalHelper}<{this.LocalName}.{this.ObjectAttribute.GoshujinClassName}, {this.LocalName}>";

            if (this.ObjectAttribute.Isolation == IsolationLevel.RepeatableRead)
            {
                this.IRepeatableReadObject = $"{ValueLinkBody.IRepeatableReadObject}<{this.LocalName}.{ValueLinkBody.WriterClassName}>";
                if (this.UniqueLink is not null)
                {
                    this.IsolationGoshujin = $"{ValueLinkBody.RepeatableReadGoshujin}<{this.UniqueLink.TypeObject.FullName}, {this.LocalName}, {this.ObjectAttribute.GoshujinClassName}, {ValueLinkBody.WriterClassName}>";
                }
            }
            else if (this.ObjectAttribute.Isolation == IsolationLevel.ReadCommitted)
            {
                if (this.UniqueLink is not null)
                {
                    this.IsolationGoshujin = $"{ValueLinkBody.ReadCommittedGoshujin}<{this.UniqueLink.TypeObject.FullName}, {this.TargetDataObject?.FullName}, {this.LocalName},{this.ObjectAttribute.GoshujinClassName}>";
                }

                if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.DerivedFromStoragePoint))
                {// Add StoragePoint helper
                    // info.StoragePointHelper.Add(this);
                }
            }
            else if (this.ObjectAttribute.Isolation == IsolationLevel.Serializable)
            {
                this.SerializableGoshujin = $"{ValueLinkBody.SerializableGoshujin}<{this.LocalName}, {this.ObjectAttribute.GoshujinClassName}>";
            }

            if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.GenerateINotifyPropertyChanged))
            {
                interfaceString += ", System.ComponentModel.INotifyPropertyChanged";
            }

            if (this.IRepeatableReadObject is not null)
            {
                interfaceString += $", {this.IRepeatableReadObject}";
            }

            if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.IntegralityEnabled))
            {
                interfaceString += $", {ValueLinkBody.IIntegralityObject}";
            }
        }

        using (var cls = ssb.ScopeBrace($"{this.AccessibilityName} partial {this.KindName} {this.LocalName}{interfaceString}"))
        {
            if (this.ObjectAttribute != null)
            {
                this.GenerateObject(ssb, info);
            }

            /*foreach (var x in this.ConstructedObjects)
            {
                if (x.ObjectAttribute == null)
                {
                    continue;
                }

                if (x.GenericsNumber > 1)
                {
                    ssb.AppendLine();
                }

                x.Generate2(ssb, info);
            }*/

            if (this.Children?.Count > 0)
            {// Generate children and loader.
                ssb.AppendLine();
                foreach (var x in this.Children)
                {
                    x.Generate(ssb, info);
                }
            }
        }
    }

    internal void GenerateObject(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        // Generate Goshujin
        this.GenerateGoshujinClass(ssb, info);
        if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.AddGoshujinProperty))
        {
            this.GenerateGoshujinProperty(ssb, info);
        }

        ssb.AppendLine($"private {this.ObjectAttribute!.GoshujinClassName}? {this.GoshujinInstanceIdentifier};");
        this.Generate_AddToGoshujin(ssb, info);
        this.Generate_RemoveFromGoshujin(ssb, info);
        this.Generate_SetGoshujin(ssb, info);
        ssb.AppendLine();

        if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.GenerateINotifyPropertyChanged))
        {// Generate PropertyChanged
            ssb.AppendLine("/// <summary>Occurs when the value of a property with <c>AutoNotify</c> has changed, or when <c>SetProperty</c> has changed a value.</summary>");
            ssb.AppendLine("public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;");
            if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.GenerateSetProperty))
            {
                this.Generate_SetProperty(ssb, info);
            }

            ssb.AppendLine();
        }

        if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.TinyhandObject))
        {// Generate SerializeIndex
            ssb.AppendLine($"private int {this.SerializeIndexIdentifier};");
            ssb.AppendLine();
        }

        if (this.Links != null)
        {// Generate Value and Link properties
            // Main link, sub, sub,,,
            foreach (var priority in this.Links.Where(a => a.MainLink == null))
            {
                var sub = this.Links.Where(a => a.MainLink == priority).ToArray();
                this.GenerateLink(ssb, info, priority, sub);
            }
        }

        if (this.ObjectAttribute?.Isolation == IsolationLevel.RepeatableRead)
        {
            this.Generate_RepeatableRead(ssb, info);
            this.Generate_EnterGoshujinMethod(ssb, info);
        }

        if (this.ObjectAttribute?.Isolation == IsolationLevel.ReadCommitted)
        {
            var overrideString = this.ObjectFlag.HasFlag(ValueLinkObjectFlag.DerivedFromStoragePoint) ? "override " : string.Empty;
            ssb.AppendLine("/// <summary>Removes this object from its owner, and deletes its data. Waits while the data is locked.</summary>");
            ssb.AppendLine("/// <param name=\"forceDeleteAfter\">The UTC time after which the object is deleted even if its data is locked. The default value waits without a limit.</param>");
            ssb.AppendLine("/// <param name=\"writeJournal\">Not used. An owner always records the deletion in its journal.</param>");
            ssb.AppendLine("/// <returns>A task that completes when the data is deleted.</returns>");
            using (var scopeMethod = ssb.ScopeBrace($"public {overrideString}Task DeleteData(DateTime forceDeleteAfter = default, bool writeJournal = true)"))
            {
                ssb.AppendLine($"if (this.{this.ObjectAttribute!.GoshujinPropertyName} is {{ }} goshujin) return goshujin.Delete(this.{this.UniqueLink?.TargetName}, forceDeleteAfter);");
                ssb.AppendLine($"else return ((IDataLocker<{this.TargetDataObject?.FullName}>)this).DeletePoint(forceDeleteAfter, false);");
            }
        }

        if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.StructuralEnabled))
        {
            this.Generate_WriteLocator(ssb, info);
        }

        if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.IntegralityEnabled))
        {
            this.GenerateObject_Integrality(ssb, info);
        }

        return;
    }

    internal void GenerateObject_Add_ClearIntegralityHash(ScopingStringBuilder ssb)
    {
        if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.IntegralityEnabled))
        {
            ssb.AppendLine($"(({ValueLinkBody.IIntegralityObject})this).ClearIntegralityHash();");
        }
    }

    internal void GenerateObject_Integrality(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        ssb.AppendLine("private ulong integralityHash;");
        using (var scopeMethod = ssb.ScopeBrace($"void {ValueLinkBody.IIntegralityObject}.ClearIntegralityHash()"))
        {
            ssb.AppendLine($"if (this.{this.GoshujinInstanceIdentifier} is {ValueLinkBody.IIntegralityObject} i) i.ClearIntegralityHash();");
            ssb.AppendLine("this.integralityHash = 0;");
        }

        ssb.AppendLine($"ulong {ValueLinkBody.IIntegralityObject}.GetIntegralityHash() => this.integralityHash != 0 ? this.integralityHash : this.integralityHash = TinyhandSerializer.GetXxHash3(this);");
    }

    internal void Generate_WriteLocator(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        if (this.UniqueLink is null ||
            this.UniqueLink.Target is null)
        {
            return;
        }

        var writeLocator = this.UniqueLink.Target.CodeWriter($"this.{this.UniqueLink.TargetName}");
        if (writeLocator is null)
        {
            return;
        }

        using (var scopeMethod = ssb.ScopeBrace($"void {TinyhandBody.IStructuralObject}.WriteLocator(ref TinyhandWriter writer)"))
        {
            using (var scopeIfNotNull = ssb.ScopeBrace($"if (this.{this.ObjectAttribute!.GoshujinPropertyName} is not null)"))
            {
                ssb.AppendLine("writer.WriteLocatorRecord();");
                ssb.AppendLine(writeLocator);
            }
        }
    }

    /*internal void GenerateGoshujin_RemoveInternal(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        var goshujinInstance = this.GoshujinInstanceIdentifier; // goshujin + "Instance";

        using (var scopeMethod = ssb.ScopeBrace($"private void {ValueLinkBody.GeneratedRemoveInternalName}({this.LocalName} x)"))
        {
            // Remove Chains
            if (this.Links != null)
            {
                foreach (var link in this.Links.Where(a => a.IsValidLink))
                {
                    ssb.AppendLine($"this.{link.ChainName}.Remove(x);");
                }
            }

            ssb.AppendLine($"x.{goshujinInstance} = null;");
        }
    }*/

    internal void Generate_SetGoshujin(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        using (var method = ssb.ScopeBrace($"static void {this.IValueLinkObjectInternal}.{ValueLinkBody.SetGoshujinName}({this.LocalName} obj, {this.ObjectAttribute!.GoshujinClassName}? g)"))
        using (var objScope = ssb.ScopeObject("obj"))
        {
            if (this.ObjectAttribute.Isolation == IsolationLevel.RepeatableRead)
            {
                using (var scopeLock = ssb.ScopeBrace($"using (var w = {ssb.FullObject}.TryLock())"))
                {
                    ssb.AppendLine($"if (w is not null) {{ w.{this.ObjectAttribute!.GoshujinPropertyName} = g; w.Commit(); }}");
                }
            }
            else
            {
                ssb.AppendLine($"if (g == {ssb.FullObject}.{this.GoshujinInstanceIdentifier}) return;");

                ssb.AppendLine($"{this.ValueLinkInternalHelper}.{ValueLinkBody.RemoveFromGoshujinName}({ssb.FullObject}, null);");
                ssb.AppendLine($"{this.ValueLinkInternalHelper}.{ValueLinkBody.AddToGoshujinName}({ssb.FullObject}, g);");
                // ssb.AppendLine($"{ssb.FullObject}.{this.GoshujinInstanceIdentifier} = g;"); // AddToGoshujin()
            }
        }
    }

    internal void Generate_AddToGoshujin(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        var goshujinInstance = this.GoshujinInstanceIdentifier; // goshujin + "Instance";

        using (var enterScope = ssb.ScopeBrace($"static void {this.IValueLinkObjectInternal}.{ValueLinkBody.AddToGoshujinName}({this.LocalName} obj, {this.ObjectAttribute!.GoshujinClassName}? g, bool writeJournal)"))
        using (var scopeParamter = ssb.ScopeObject("obj"))
        {
            ssb.AppendLine($"{ssb.FullObject}.{goshujinInstance} = g;");

            if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.StructuralEnabled))
            {
                ssb.AppendLine($"(({TinyhandBody.IStructuralObject}){ssb.FullObject}).SetupStructure(g);");
                ssb.AppendLine($"(({TinyhandBody.IStructuralObject}){ssb.FullObject}).StructuralRoot?.AddToSaveQueue();");
            }

            using (var scopeIfNull2 = ssb.ScopeBrace($"if (g != null)"))
            {// Add Chains
                if (this.Links != null)
                {
                    foreach (var link in this.Links)
                    {
                        if (link.AutoLink)
                        {
                            this.Generate_AddLink(ssb, info, link, "g");
                        }
                    }
                }

                if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.IntegralityEnabled))
                {
                    ssb.AppendLine($"(({ValueLinkBody.IIntegralityObject})g).ClearIntegralityHash();");
                }

                if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.StructuralEnabled))
                {
                    this.CodeJournal2(ssb, null, this.ITinyhandCustomJournalImplementation);
                }
            }
        }
    }

    internal void Generate_RemoveFromGoshujin(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        var goshujinInstance = this.GoshujinInstanceIdentifier; // goshujin + "Instance";

        using (var enterScope = ssb.ScopeBrace($"static bool {this.IValueLinkObjectInternal}.{ValueLinkBody.RemoveFromGoshujinName}({this.LocalName} obj, {this.ObjectAttribute!.GoshujinClassName}? g, bool writeJournal)"))
        using (var scopeParamter = ssb.ScopeObject("obj"))
        {
            /*if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.AddSyncObject))
            {
                this.Generate_LockedGoshujinStatement(ssb, info, CodeRemove);
            }
            else*/
            {
                CodeRemove();
            }

            void CodeRemove()
            {
                ssb.AppendLine($"if ({ssb.FullObject}.{goshujinInstance} == null) return g == null;");
                ssb.AppendLine($"else if (g != null && g != {ssb.FullObject}.{goshujinInstance}) return false;");

                // Remove Chains
                if (this.Links != null)
                {
                    foreach (var link in this.Links.Where(a => a.IsValidLink))
                    {
                        var refLink = $", ref {ssb.FullObject}.{link.LinkName}";
                        if (link.RemovedMethodName != null)
                        {
                            using (var scopeRemove = ssb.ScopeBrace($"if ({ssb.FullObject}.{goshujinInstance}.{link.ChainName}.Remove({ssb.FullObject}{refLink}))"))
                            {
                                ssb.AppendLine($"{ssb.FullObject}.{link.RemovedMethodName}();");
                            }
                        }
                        else
                        {
                            ssb.AppendLine($"{ssb.FullObject}.{goshujinInstance}.{link.ChainName}.Remove({ssb.FullObject}{refLink});");
                        }
                    }
                }

                if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.IntegralityEnabled))
                {
                    ssb.AppendLine($"(({ValueLinkBody.IIntegralityObject}){ssb.FullObject}.{goshujinInstance}).ClearIntegralityHash();");
                }

                if (this.UniqueLink is not null && this.ObjectFlag.HasFlag(ValueLinkObjectFlag.StructuralEnabled))
                {
                    this.CodeJournal2(ssb, this.UniqueLink.Target, this.ITinyhandCustomJournalImplementation);
                }

                ssb.AppendLine($"{ssb.FullObject}.{goshujinInstance} = null;");

                if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.StructuralEnabled))
                {
                    ssb.AppendLine($"(({TinyhandBody.IStructuralObject}){ssb.FullObject}).StructuralRoot?.AddToSaveQueue();");
                    ssb.AppendLine($"(({TinyhandBody.IStructuralObject}){ssb.FullObject}).SetupStructure(null);");
                }

                ssb.AppendLine("return true;");
            }
        }
    }

    internal void Generate_EnterGoshujinMethod(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        ssb.AppendLine($"private static Lock {ValueLinkBody.GeneratedNullLockName} = new();");
        ssb.AppendLine($"private Lock {ValueLinkBody.GeneratedGoshujinLockName} => this.{this.GoshujinInstanceIdentifier}?.LockObject ?? {ValueLinkBody.GeneratedNullLockName};");
    }

    internal void Generate_RepeatableRead(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        // this.Generate_RepeatableRead_Reader(ssb, info);
        this.Generate_RepeatableRead_WriterClass(ssb, info);
        this.Generate_RepeatableRead_Other(ssb, info);
    }

    /*internal void Generate_RepeatableRead_Reader(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        using (var scopeClass = ssb.ScopeBrace($"public readonly struct {ValueLinkBody.ReaderStructName}"))
        {
            using (var scopeConstructor = ssb.ScopeBrace($"public {ValueLinkBody.ReaderStructName}({this.SimpleName} instance)"))
            {
                ssb.AppendLine("this.Instance = instance;");
            }

            ssb.AppendLine();

            ssb.AppendLine($"public readonly {this.SimpleName} Instance;");
            ssb.AppendLine($"public {ValueLinkBody.WriterClassName} {ValueLinkBody.LockMethodName}() => this.Instance.{ValueLinkBody.LockMethodName}();");
            ssb.AppendLine($"public Task<{ValueLinkBody.WriterClassName}?> {ValueLinkBody.TryLockMethodName}(int millisecondsTimeout, CancellationToken cancellationToken) => this.Instance.{ValueLinkBody.TryLockMethodName}(millisecondsTimeout, cancellationToken);");
            ssb.AppendLine($"public Task<{ValueLinkBody.WriterClassName}?> {ValueLinkBody.TryLockMethodName}(int millisecondsTimeout) => this.Instance.{ValueLinkBody.TryLockMethodName}(millisecondsTimeout);");

            ssb.AppendLine();

            if (this.Members is not null)
            {
                foreach (var x in this.Members)
                {
                    x.GenerateReaderProperty(ssb);
                }
            }
        }
    }*/

    internal void Generate_RepeatableRead_WriterClass(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        var disposedIdentifier = this.Identifier.GetIdentifier();
        ssb.AppendLine();
        ssb.AppendLine("/// <summary>Edits a copy of a record. Set its properties, call <c>Commit</c> to publish the copy, and dispose the writer.</summary>");
        ssb.AppendLine("/// <remarks>Get a writer from <c>TryLock</c> or <c>TryLockAsync</c> of the owner or of the record. Only one writer at a time can edit a record. Copies are shallow: replace a list or another object in the record instead of changing it.</remarks>");

        using (var scopeClass = ssb.ScopeBrace($"public partial class {ValueLinkBody.WriterClassName} : IDisposable"))
        {
            ssb.AppendLine("/// <summary>For generated code. Get a writer from <c>TryLock</c> or <c>TryLockAsync</c>.</summary>");
            using (var scopeConstructor = ssb.ScopeBrace($"public {ValueLinkBody.WriterClassName}({this.LocalName} instance)"))
            {
                ssb.AppendLine("this.original = instance;");
                // ssb.AppendLine($"this.{this.ObjectAttribute!.GoshujinPropertyName} = instance.{this.ObjectAttribute!.GoshujinPropertyName};");
            }

            ssb.AppendLine();

            ssb.AppendLine("/// <summary>Gets the edited copy, for example to call its methods. Change its members with the properties of the writer, because <c>Commit</c> does not notice when a key of the copy is changed directly.</summary>");
            ssb.AppendLine($"public {this.LocalName} Instance {{ get {{ ObjectDisposedException.ThrowIf(this.{disposedIdentifier}, this); return this.instance ??= this.original with {{ }}; }} }}");
            ssb.AppendLine($"private {this.LocalName} original;");
            ssb.AppendLine($"private {this.LocalName}? instance;");
            ssb.AppendLine($"private bool __erase_flag__;");
            ssb.AppendLine($"private bool {disposedIdentifier};");

            ssb.AppendLine();

            this.Generate_RepeatableRead_WriterClass_Commit(ssb, disposedIdentifier);

            ssb.AppendLine("/// <summary>Deletes the record with the next <c>Commit</c>.</summary>");
            ssb.AppendLine($"public void Delete() {{ ObjectDisposedException.ThrowIf(this.{disposedIdentifier}, this); this.__erase_flag__ = true; }}");
            ssb.AppendLine("/// <summary>Discards the changes since the last <c>Commit</c>. You can continue to use the writer.</summary>");
            using (var scopeRollback = ssb.ScopeBrace($"public void Rollback()"))
            {
                ssb.AppendLine($"ObjectDisposedException.ThrowIf(this.{disposedIdentifier}, this);");
                ssb.AppendLine("this.instance = null;");
                ssb.AppendLine("this.__erase_flag__ = false;");
                if (this.Members is not null)
                {
                    foreach (var x in this.Members)
                    {
                        if (x.ChangedName is not null)
                        {
                            ssb.AppendLine($"this.{x.ChangedName} = false;");
                        }
                    }
                }
            }

            ssb.AppendLine("/// <summary>Discards the changes that are not committed, and lets other writers edit the record. A new record that was never committed is removed from its owner.</summary>");
            using (var scopeDispose = ssb.ScopeBrace($"public void Dispose()"))
            {
                ssb.AppendLine($"if (this.{disposedIdentifier}) return;");
                ssb.AppendLine($"this.{disposedIdentifier} = true;");
                using (var scopeTry = ssb.ScopeBrace("try"))
                {
                    ssb.AppendLine($"var goshujin = this.original.{this.GoshujinInstanceIdentifier};");

                    // Creation journals the add, so an abandoned record must journal its removal.
                    ssb.AppendLine($"if (goshujin is not null) {{ using (goshujin.LockObject.EnterScope()) {{ try {{ if (this.original.State == RepeatableReadObjectState.Created) {this.ValueLinkInternalHelper}.{ValueLinkBody.RemoveFromGoshujinName}(this.original, null, true); }} finally {{ (({ValueLinkBody.IRepeatableReadSemaphore})goshujin).ReleaseOne(); }} }} }}");
                }

                using (var scopeFinally = ssb.ScopeBrace("finally"))
                {
                    ssb.AppendLine("this.instance = null;");
                    ssb.AppendLine($"this.original.{ValueLinkBody.WriterSemaphoreName}.Exit();");
                }
            }

            // ssb.AppendLine($"public {this.ObjectAttribute!.GoshujinClassName}? {this.ObjectAttribute!.GoshujinPropertyName} {{ get; set; }}");
            ssb.AppendLine("/// <summary>Gets or sets the owner of the record. <c>Commit</c> moves the record to the new owner, or removes it if the owner is <see langword=\"null\"/>.</summary>");
            ssb.AppendLine($"public {this.ObjectAttribute!.GoshujinClassName}? {this.ObjectAttribute!.GoshujinPropertyName} {{ get {{ ObjectDisposedException.ThrowIf(this.{disposedIdentifier}, this); return (this.instance ?? this.original).{this.GoshujinInstanceIdentifier}; }} set {{ ObjectDisposedException.ThrowIf(this.{disposedIdentifier}, this); if (!ReferenceEquals((this.instance ?? this.original).{this.GoshujinInstanceIdentifier}, value)) this.Instance.{this.GoshujinInstanceIdentifier} = value; }} }}");

            if (this.Members is not null)
            {
                foreach (var x in this.Members)
                {
                    if (x.Object.KeyAttribute?.PropertyAccessibility == PropertyAccessibility.GetterOnly)
                    {// getter-only
                        x.GenerateReaderProperty(ssb, disposedIdentifier);
                    }
                    else
                    {
                        x.GenerateWriterProperty(ssb, disposedIdentifier);
                        if (x.ChangedName is not null)
                        {
                            ssb.AppendLine($"private bool {x.ChangedName};");
                        }
                    }
                }
            }
        }
    }

    internal void Generate_RepeatableRead_WriterClass_Commit(ScopingStringBuilder ssb, string disposedIdentifier)
    {
        ssb.AppendLine("/// <summary>Publishes the edited copy in all chains, or deletes the record after <c>Delete</c>. You can continue to use the writer.</summary>");
        ssb.AppendLine("/// <returns>The current version of the record, or <see langword=\"null\"/> if the copy cannot be published, for example because another record has the unique key. In this case, the changes are kept.</returns>");
        using (var scopeRollback = ssb.ScopeBrace($"public {this.LocalName}? Commit()"))
        {
            ssb.AppendLine($"ObjectDisposedException.ThrowIf(this.{disposedIdentifier}, this);");
            using (var scopeEmptyCommit = ssb.ScopeBrace("if (this.instance is null)"))
            {
                using (var scopeEraseFlag = ssb.ScopeBrace("if (this.__erase_flag__)"))
                {
                    ssb.AppendLine("this.instance ??= this.original with { };");
                }

                using (var scopeEraseFlag = ssb.ScopeBrace("else"))
                {// Publish a new record; a record deleted by an earlier commit stays obsolete.
                    ssb.AppendLine("if (this.original.State == RepeatableReadObjectState.Created) this.original.State = RepeatableReadObjectState.Valid;");
                    ssb.AppendLine("return this.original;");
                }
            }

            ssb.AppendLine($"if (this.__erase_flag__) this.instance.{this.GoshujinInstanceIdentifier} = null;");
            ssb.AppendLine($"var goshujin = this.original.{this.GoshujinInstanceIdentifier};");
            using (var scopeSame = ssb.ScopeBrace($"if (goshujin == this.{this.ObjectAttribute!.GoshujinPropertyName})"))
            {
                using (var scopeGoshujin = ssb.ScopeBrace($"if (goshujin is not null)"))
                {
                    var scopeLock = this.ScopeLock(ssb, "goshujin");

                    // Check unique
                    if (this.UniqueLink is { } link &&
                        link.Member is { } member &&
                        member.ChangedName is not null)
                    {
                        ssb.AppendLine($"if (this.{member.ChangedName} && goshujin.{this.UniqueLink.ChainName}.FindFirst(this.instance.{member.Object.SimpleName}) is {{ }} conflictingObject && !ReferenceEquals(conflictingObject, this.original)) return default;");
                    }

                    // Replace instance
                    if (this.Links is not null)
                    {
                        foreach (var x in this.Links)
                        {
                            if (!x.IsValidLink)
                            {
                                continue;
                            }

                            ssb.AppendLine($"goshujin.{x.ChainName}.UnsafeReplaceInstance(this.original, this.instance);");
                        }
                    }

                    // Set chains
                    if (this.Members is not null)
                    {
                        foreach (var x in this.Members)
                        {
                            if (x.ChangedName is not null)
                            {
                                if (this.Links is not null)
                                {
                                    foreach (var linkage in this.Links.Where(y => y.Member == x && y.RequiresTarget))
                                    {
                                        ssb.AppendLine($"if (this.{x.ChangedName}) goshujin.{linkage.ChainName}.Add(this.instance.{x.Object.SimpleName}, this.instance, ref this.instance.{linkage.LinkName});");
                                    }
                                }

                                // ssb.AppendLine($"this.{x.ChangedName} = false;");
                            }
                        }
                    }

                    if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.StructuralEnabled))
                    {
                        ssb.AppendLine();
                        this.CodeJournal3(ssb, this.ITinyhandCustomJournalImplementation);
                    }

                    scopeLock?.Dispose();
                }
            }

            using (var scopeDifferent = ssb.ScopeBrace("else"))
            {
                // ssb.AppendLine($"var @interface = ({this.IValueLinkObjectInternal})this.instance;");

                using (var scopeGoshujin = ssb.ScopeBrace($"if (this.{this.ObjectAttribute!.GoshujinPropertyName} is not null)"))
                {
                    using (var scopeLock = ssb.ScopeBrace($"using (this.{this.ObjectAttribute!.GoshujinPropertyName}.LockObject.EnterScope())"))
                    {
                        if (this.UniqueLink is not null)
                        {// The key may have no writer member, so read it from the record itself.
                            ssb.AppendLine($"if (this.{this.ObjectAttribute!.GoshujinPropertyName}.{this.UniqueLink.ChainName}.ContainsKey(this.instance.{this.UniqueLink.TargetName})) return default;");
                        }

                        ssb.AppendLine($"if (!(({ValueLinkBody.IRepeatableReadSemaphore})this.{this.ObjectAttribute!.GoshujinPropertyName}).TryAcquireOne()) return default;");

                        if (this.Links is not null)
                        {
                            foreach (var ln in this.Links)
                            {
                                if (!string.IsNullOrEmpty(ln.LinkName))
                                {
                                    ssb.AppendLine($"this.instance.{ln.LinkName} = default;");
                                }
                            }
                        }

                        // A throwing link hook leaves the move incomplete; the writer still owns only the source acquisition.
                        ssb.AppendLine($"try {{ {this.ValueLinkInternalHelper}.{ValueLinkBody.AddToGoshujinName}(this.instance, this.{this.ObjectAttribute!.GoshujinPropertyName}); }} catch {{ (({ValueLinkBody.IRepeatableReadSemaphore})this.{this.ObjectAttribute!.GoshujinPropertyName}).ReleaseOne(); throw; }}");
                    }
                }

                ssb.AppendLine($"if (goshujin is not null) {{ using (goshujin.LockObject.EnterScope()) {{ {this.ValueLinkInternalHelper}.{ValueLinkBody.RemoveFromGoshujinName}(this.original, null); (({ValueLinkBody.IRepeatableReadSemaphore})goshujin).ReleaseOne(); }} }}");
            }

            // Structural
            if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.StructuralEnabled))
            {
                ssb.AppendLine($"(({TinyhandBody.IStructuralObject})this.instance).SetupStructure(this.{this.ObjectAttribute!.GoshujinPropertyName});");
            }

            ssb.AppendLine($"this.original.State = {ValueLinkBody.RepeatableReadObjectState}.Obsolete;");
            ssb.AppendLine("this.original = this.instance;");

            using (var scopeDelete = ssb.ScopeBrace($"if (this.__erase_flag__)"))
            {
                ssb.AppendLine("this.instance.State = RepeatableReadObjectState.Obsolete;");
                if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.StructuralEnabled))
                {
                    ssb.AppendLine($"(({TinyhandBody.IStructuralObject})this.instance).DeleteData().ConfigureAwait(false).GetAwaiter().GetResult();");
                }
            }

            using (var scopeElse = ssb.ScopeBrace($"else"))
            {
                ssb.AppendLine("this.instance.State = RepeatableReadObjectState.Valid;");
            }

            ssb.AppendLine("this.Rollback();");
            ssb.AppendLine($"return this.original;");
        }
    }

    internal void Generate_RepeatableRead_Other(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        ssb.AppendLine();
        ssb.AppendLine("/// <summary>Gets the state of this version of the record: <c>Valid</c> (current), <c>Obsolete</c> (replaced or deleted), or <c>Created</c> (not committed yet).</summary>");
        ssb.AppendLine($"public {ValueLinkBody.RepeatableReadObjectState} State {{ get; private set; }}");

        var semaphore = $"this.{this.GoshujinInstanceIdentifier} as {ValueLinkBody.IRepeatableReadSemaphore}";
        ssb.AppendLine("/// <summary>Waits without a limit until no other writer edits the record, and returns a writer.</summary>");
        ssb.AppendLine("/// <returns>A writer, which must be disposed, or <see langword=\"null\"/> if this version of the record has been replaced or deleted, or its owner is not valid.</returns>");
        ssb.AppendLine($"public {ValueLinkBody.WriterClassName}? TryLock() => (({this.IRepeatableReadObject})this).TryLockInternal({semaphore});");
        ssb.AppendLine("/// <summary>Waits up to <c>ValueLinkSettings.LockTimeout</c> until no other writer edits the record, and returns a writer.</summary>");
        ssb.AppendLine("/// <returns>A writer, which must be disposed, or <see langword=\"null\"/> if the wait timed out, this version of the record has been replaced or deleted, or its owner is not valid.</returns>");
        ssb.AppendLine($"public ValueTask<{ValueLinkBody.WriterClassName}?> {ValueLinkBody.TryLockAsyncMethodName}() => (({this.IRepeatableReadObject})this).TryLockInternalAsync({semaphore});");
        ssb.AppendLine("/// <summary>Waits until no other writer edits the record, and returns a writer.</summary>");
        ssb.AppendLine("/// <param name=\"millisecondsTimeout\">The maximum time to wait in milliseconds. -1 waits without a limit.</param>");
        ssb.AppendLine("/// <returns>A writer, which must be disposed, or <see langword=\"null\"/> if the wait timed out, this version of the record has been replaced or deleted, or its owner is not valid.</returns>");
        ssb.AppendLine($"public ValueTask<{ValueLinkBody.WriterClassName}?> {ValueLinkBody.TryLockAsyncMethodName}(int millisecondsTimeout) => (({this.IRepeatableReadObject})this).TryLockInternalAsync({semaphore}, millisecondsTimeout);");
        ssb.AppendLine("/// <summary>Waits until no other writer edits the record, and returns a writer.</summary>");
        ssb.AppendLine("/// <param name=\"millisecondsTimeout\">The maximum time to wait in milliseconds. -1 waits without a limit.</param>");
        ssb.AppendLine("/// <param name=\"cancellationToken\">A token that cancels the wait with an <c>OperationCanceledException</c>.</param>");
        ssb.AppendLine("/// <returns>A writer, which must be disposed, or <see langword=\"null\"/> if the wait timed out, this version of the record has been replaced or deleted, or its owner is not valid.</returns>");
        ssb.AppendLine($"public ValueTask<{ValueLinkBody.WriterClassName}?> {ValueLinkBody.TryLockAsyncMethodName}(int millisecondsTimeout, CancellationToken cancellationToken) => (({this.IRepeatableReadObject})this).TryLockInternalAsync({semaphore}, millisecondsTimeout, cancellationToken);");

        ssb.AppendLine($"private Arc.Threading.SemaphoreLock {ValueLinkBody.WriterSemaphoreName} = new();");

        // Internal
        ssb.AppendLine($"Lock {this.IRepeatableReadObject}.GoshujinLockObjectInternal => this.{ValueLinkBody.GeneratedGoshujinLockName};");
        ssb.AppendLine($"Arc.Threading.SemaphoreLock {this.IRepeatableReadObject}.WriterSemaphoreInternal => this.{ValueLinkBody.WriterSemaphoreName};");
        ssb.AppendLine($"{ValueLinkBody.WriterClassName} {this.IRepeatableReadObject}.NewWriterInternal() => new {ValueLinkBody.WriterClassName}(this);");
    }

    internal void Generate_SetProperty(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        ssb.AppendLine("/// <summary>Changes a field, and raises <c>PropertyChanged</c> if the new value is different. For the setters of your own properties.</summary>");
        ssb.AppendLine("/// <returns><see langword=\"true\"/> if the value was changed; otherwise, <see langword=\"false\"/>.</returns>");
        using (var scopeMethod = ssb.ScopeBrace("protected virtual bool SetProperty<T>(ref T storage, T value, [CallerMemberName] string? propertyName = null)"))
        {
            using (var scopeIf = ssb.ScopeBrace("if (EqualityComparer<T>.Default.Equals(storage, value))"))
            {
                ssb.AppendLine("return false;");
            }

            ssb.AppendLine("storage = value;");
            ssb.AppendLine("this.PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(propertyName));");
            ssb.AppendLine("return true;");
        }
    }

    internal void GenerateLink(ScopingStringBuilder ssb, GeneratorInformation info, Linkage main, Linkage[] sub)
    {
        var tinyhandProperty = this.TinyhandAttribute is not null &&
            main.Target?.AllAttributes.Any(x => x.FullName == Tinyhand.Generator.KeyAttributeMock.FullName || x.FullName == Tinyhand.Generator.MemberNameAsKeyAttributeMock.FullName) == true;

        if (main.AddValue)
        {// Value property
            this.GenerateLink_Property(ssb, info, main, sub);
        }

        if (tinyhandProperty)
        {
            this.GenerateLink_Update(ssb, info, main, sub);
        }

        ssb.AppendLine();

        this.GenerateLink_Link(ssb, info, main);
        foreach (var x in sub)
        {
            this.GenerateLink_Link(ssb, info, x);
        }
    }

    internal void GenerateLink_Update(ScopingStringBuilder ssb, GeneratorInformation info, Linkage main, Linkage[] sub)
    {
        using (var scopeUpdate = ssb.ScopeBrace($"private void __gen_cl_update_{main.TargetName}()"))
        {
            using (var obj = ssb.ScopeObject("this"))
            {
                if (main.IsValidLink)
                {
                    this.Generate_AddLink(ssb, info, main, $"this.{this.GoshujinInstanceIdentifier}?");
                }

                foreach (var x in sub.Where(a => a.IsValidLink))
                {
                    this.Generate_AddLink(ssb, info, x, $"this.{this.GoshujinInstanceIdentifier}?");
                }

                this.GenerateObject_Add_ClearIntegralityHash(ssb);
            }
        }
    }

    internal void GenerateLink_Property(ScopingStringBuilder ssb, GeneratorInformation info, Linkage main, Linkage[] sub)
    {
        var target = main.Target;
        if (target == null || target.TypeObject == null || target.TypeObjectWithNullable == null || string.IsNullOrEmpty(main.ValueName))
        {
            return;
        }

        if (main.LinkedObject.IsPartialProperty &&
            main.LinkedObject.ObjectFlag.HasFlag(ValueLinkObjectFlag.HasKeyOrMemberNameAsKey))
        {// Tinyhand generates the target property.
            return;
        }

        VisceralProperty property;
        string partialString = string.Empty;
        string targetString;
        var requiredString = main.LinkedObject.IsRequired ? "required " : string.Empty;
        if (main.LinkedObject.IsPartialProperty)
        {
            partialString = "partial ";
            targetString = "field";
            property = main.LinkedObject.Property_Accessibility;
        }
        else
        {
            targetString = $"this.{main.TargetName}";
            property = new(main.GetterAccessibility, main.SetterAccessibility, false);
        }

        string? notificationArgs = null;
        if (main.AutoNotify && this.PropertyChangedDeclaration != DeclarationCondition.NotDeclared)
        {
            notificationArgs = this.Identifier.GetIdentifier();
            ssb.AppendLine($"private static readonly System.ComponentModel.PropertyChangedEventArgs {notificationArgs} = new(\"{main.ValueName}\");");
        }

        if (!main.LinkedObject.IsPartialProperty)
        {// The declaration of a partial property has its own documentation.
            ssb.AppendLine($"/// <summary>{this.GetValueSummary(main, sub)}</summary>");
        }

        using (var scopeProperty = ssb.ScopeBrace($"{property.DeclarationAccessibility.AccessibilityToStringPlusSpace()}{requiredString}{partialString}{target.TypeObjectWithNullable.FullNameWithNullable} {main.ValueName}"))
        {
            ssb.AppendLine($"{property.GetterName} => {targetString};");
            using (var scopeSet = ssb.ScopeBrace($"{property.SetterName}"))
            {
                var compare = $"if (!EqualityComparer<{target.TypeObjectWithNullable.FullNameWithNullable}>.Default.Equals(value, {targetString}))";

                using (var scopeCompare = ssb.ScopeBrace(compare))
                {
                    /*if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.EnableLock))
                    {// Withdraw lock feature
                        ssb.AppendLine($"var lockObject = this.{ValueLinkBody.GeneratedEnterName}();");
                    }*/

                    ssb.AppendLine($"{targetString} = value;");

                    // if (main.AutoLink) // Even if AutoLink is false, update the Link when the Value property changes (but do not auto-link when the Goshujin changes).
                    {
                        using (var obj = ssb.ScopeObject("this"))
                        {
                            if (main.IsValidLink)
                            {
                                this.Generate_AddLink(ssb, info, main, $"this.{this.GoshujinInstanceIdentifier}?");
                            }

                            foreach (var x in sub.Where(a => a.IsValidLink))
                            {
                                this.Generate_AddLink(ssb, info, x, $"this.{this.GoshujinInstanceIdentifier}?");
                            }

                            this.GenerateObject_Add_ClearIntegralityHash(ssb);

                            if (notificationArgs is not null)
                            {
                                this.Generate_Notify(ssb, info, notificationArgs);
                            }
                        }
                    }

                    /*if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.EnableLock))
                    {// Withdraw lock feature
                        ssb.AppendLine($"lockObject.Exit();");
                    }*/
                }
            }
        }
    }

    internal void GenerateLink_Link(ScopingStringBuilder ssb, GeneratorInformation info, Linkage x)
    {
        if (x.Type == ChainType.None)
        {
            return;
        }

        ssb.AppendLine($"/// <summary>The position of this object in <c>{x.ChainName}</c>.</summary>");
        if (x.RequiresTarget && x.Target != null && x.Target.TypeObject != null)
        {
            ssb.AppendLine($"{x.GetterAccessibility.AccessibilityToString()} {x.Type.ChainTypeToName()}<{x.Target!.TypeObjectWithNullable!.FullNameWithNullable}, {this.LocalName}>.Link {x.LinkName};");
        }
        else
        {
            ssb.AppendLine($"{x.GetterAccessibility.AccessibilityToString()} {x.Type.ChainTypeToName()}<{this.LocalName}>.Link {x.LinkName};");
        }

        ssb.AppendLine();
    }

    internal void Generate_Notify(ScopingStringBuilder ssb, GeneratorInformation info, string notificationArgs)
    {
        if (this.PropertyChangedDeclaration == DeclarationCondition.ImplicitlyDeclared)
        {
            ssb.AppendLine($"this.PropertyChanged?.Invoke(this, {notificationArgs});");
        }
        else if (this.PropertyChangedDeclaration == DeclarationCondition.ExplicitlyDeclared)
        {
            ssb.AppendLine($"this.{this.ObjectAttribute!.PropertyChangedEventName}?.Invoke(this, {notificationArgs});");
        }
    }

    internal void Generate_AddLink(ScopingStringBuilder ssb, GeneratorInformation info, Linkage link, string prefix)
    {
        if (!link.IsValidLink)
        {// Invalid link
            return;
        }

        ScopingStringBuilder.IScope? scopePredicate = null;
        if (link.PredicateMethodName != null)
        {
            scopePredicate = ssb.ScopeBrace($"if ({ssb.FullObject}.{link.PredicateMethodName}())");
        }

        var refLink = $", ref {ssb.FullObject}.{link.LinkName}";
        if (link.Type == ChainType.Ordered || link.Type == ChainType.ReverseOrdered || link.Type == ChainType.Unordered)
        {
            ssb.AppendLine($"{prefix}.{link.ChainName}.Add({ssb.FullObject}.{link.Target!.SimpleName}, {ssb.FullObject}{refLink});");
        }
        else if (link.Type == ChainType.LinkedList)
        {
            ssb.AppendLine($"{prefix}.{link.ChainName}.AddLast({ssb.FullObject}{refLink});");
        }
        else if (link.Type == ChainType.StackList)
        {
            ssb.AppendLine($"{prefix}.{link.ChainName}.Push({ssb.FullObject}{refLink});");
        }
        else if (link.Type == ChainType.QueueList)
        {
            ssb.AppendLine($"{prefix}.{link.ChainName}.Enqueue({ssb.FullObject}{refLink});");
        }
        else
        {
            ssb.AppendLine($"{prefix}.{link.ChainName}.Add({ssb.FullObject}{refLink});");
        }

        if (link.AddedMethodName != null)
        {
            ssb.AppendLine($"{ssb.FullObject}.{link.AddedMethodName}();");
        }

        if (scopePredicate != null)
        {
            scopePredicate.Dispose();
        }
    }

    internal void GenerateGoshujinClass(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        string goshujinInterface;
        if (this.IsolationGoshujin is not null)
        {
            goshujinInterface = $" : {this.IsolationGoshujin}, IGoshujin";
        }
        else if (this.SerializableGoshujin is not null)
        {
            goshujinInterface = $" : {this.SerializableGoshujin}, IGoshujin<{this.LocalName}>";
        }
        else
        {
            goshujinInterface = $" : IGoshujin<{this.LocalName}>";
        }

        if (this.PrimaryLink is not null &&
            this.ObjectAttribute?.Isolation != IsolationLevel.ReadCommitted)
        {// IEnumerable
            goshujinInterface += $", IEnumerable, IEnumerable<{this.LocalName}>";
        }

        if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.TinyhandObject))
        {// ITinyhandSerializable
            goshujinInterface += $", ITinyhandSerializable<{this.GoshujinFullName}>, ITinyhandReconstructable<{this.GoshujinFullName}>, ITinyhandCloneable<{this.GoshujinFullName}>, ITinyhandSerializable, ITinyhandSingleLayoutSerializable";
        }

        if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.StructuralEnabled))
        {// IStructuralObject
            goshujinInterface += $", IStructuralObject";
        }

        if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.AddSerializableSemaphore))
        {// ISerializableSemaphore
            goshujinInterface += $", {ValueLinkBody.ISerializableSemaphore}";
        }
        else if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.AddReadCommittedSemaphore))
        {// IReadCommittedLockProvider
            goshujinInterface += $", {ValueLinkBody.IReadCommittedLockProvider}";
        }
        else if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.AddRepeatableReadSemaphore))
        {// IRepeatableReadSemaphore
            goshujinInterface += $", {ValueLinkBody.IRepeatableReadSemaphore}";
        }

        /*if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.AddLockable))
        {// ILockable
            goshujinInterface += $", Arc.Threading.ILockable";
        }*/

        if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.EquatableObject))
        {
            goshujinInterface += $", Tinyhand.IEquatableObject";
        }

        if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.IntegralityEnabled))
        {
            goshujinInterface += $", {ValueLinkBody.IIntegralityGoshujin}";
        }

        /*if (this.RepeatableReadGoshujin is not null)
        {
            goshujinInterface += $", {this.RepeatableReadGoshujin}";
        }*/

        ssb.AppendLine($"/// <summary>{this.GetGoshujinSummary()}</summary>");
        using (var scopeClass = ssb.ScopeBrace("public partial class " + this.ObjectAttribute!.GoshujinClassName + goshujinInterface))
        {
            // Constructor
            this.GenerateGoshujin_Constructor(ssb, info);

            if (this.ObjectAttribute.Isolation == IsolationLevel.ReadCommitted)
            {
                this.GenerateGoshujin_IGoshujin(ssb, info);
                ssb.AppendLine();
            }
            else
            {
                this.GenerateGoshujin_Add(ssb, info);
                this.GenerateGoshujin_Remove(ssb, info);
                this.GenerateGoshujin_IGoshujin(ssb, info);
                ssb.AppendLine();
            }

            this.GenerateGoshujin_Chain(ssb, info);

            if (this.PrimaryLink is not null)
            {// IEnumerable, Count
                ssb.AppendLine();

                if (this.ObjectAttribute.Isolation != IsolationLevel.ReadCommitted)
                {
                    ssb.AppendLine($"IEnumerator<{this.LocalName}> IEnumerable<{this.LocalName}>.GetEnumerator() => this.{this.PrimaryLink.ChainName}.GetEnumerator();");
                    ssb.AppendLine($"System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => this.{this.PrimaryLink.ChainName}.GetEnumerator();");
                }

                ssb.AppendLine("/// <summary>Gets the number of objects in this owner.</summary>");
                ssb.AppendLine($"public int Count => this.{this.PrimaryLink.ChainName}.Count;");
            }

            if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.TinyhandObject))
            {
                info.UseTinyhand = true;
                this.GenerateGoshujin_Tinyhand(ssb, info);

                if (this.ConstructedObjects != null)
                {
                    foreach (var x in this.ConstructedObjects)
                    {
                        if (x != this)
                        {// Set closed generic type information for formatter.
                            x.GoshujinFullName = x.FullName + "." + this.ObjectAttribute!.GoshujinClassName;
                        }
                    }
                }

                if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.StructuralEnabled))
                {
                    this.GenerateGosjujin_Structural(ssb, info);
                }
            }

            if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.AddSerializableSemaphore))
            {
                var overridePrefix = (this.IsolationGoshujin is null && this.SerializableGoshujin is null) ? string.Empty : "override ";
                ssb.AppendLine("private SemaphoreLock lockObject = new();");
                ssb.AppendLine("/// <summary>Gets the lock of this owner: <c>using (owner.LockObject.EnterScope())</c>. It is not reentrant.</summary>");
                ssb.AppendLine($"public {overridePrefix}SemaphoreLock LockObject => this.lockObject;");
                ssb.AppendLine($"SemaphoreLock {ValueLinkBody.ISerializableSemaphore}.LockObject => this.lockObject;");
            }
            else if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.AddReadCommittedSemaphore))
            {
                var overridePrefix = (this.IsolationGoshujin is null && this.SerializableGoshujin is null) ? string.Empty : "override ";
                ssb.AppendLine("private Lock lockObject = new();");
                ssb.AppendLine("/// <summary>Gets the lock that protects the chains of this owner: <c>using (owner.LockObject.EnterScope())</c>.</summary>");
                ssb.AppendLine($"public {overridePrefix}Lock LockObject => this.lockObject;");
                ssb.AppendLine($"Lock {ValueLinkBody.IReadCommittedLockProvider}.LockObject => this.lockObject;");
            }
            else if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.AddRepeatableReadSemaphore))
            {
                var overridePrefix = (this.IsolationGoshujin is null && this.SerializableGoshujin is null) ? string.Empty : "override ";
                ssb.AppendLine("private Lock lockObject = new();");
                ssb.AppendLine("/// <summary>Gets the lock that protects the chains of this owner: <c>using (owner.LockObject.EnterScope())</c>.</summary>");
                ssb.AppendLine($"public {overridePrefix}Lock LockObject => this.lockObject;");
                ssb.AppendLine($"Lock {ValueLinkBody.IRepeatableReadSemaphore}.LockObject => this.lockObject;");
            }

            if (this.IsolationGoshujin is not null && this.UniqueLink is not null)
            {
                ssb.AppendLine("/// <inheritdoc/>");
                ssb.AppendLine($"protected override {this.LocalName}? FindObject({this.UniqueLink.TypeObject.FullName} key) => this.{this.UniqueLink.ChainName}.FindFirst(key);");

                ssb.AppendLine("/// <inheritdoc/>");
                using (var scopeNewObject = ssb.ScopeBrace($"protected override {this.LocalName} NewObject({this.UniqueLink.TypeObject.FullName} key)"))
                {
                    if (this.TinyhandAttribute?.UseServiceProvider == true)
                    {
                        ssb.AppendLine($"var obj = ({this.FullName})TinyhandSerializer.GetService(typeof({this.FullName}));");
                    }
                    else if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.NoDefaultConstructor))
                    {
                        ssb.AppendLine($"var obj = {this.FullName}.{ValueLinkBody.UnsafeConstructorName}();");
                    }
                    else
                    {
                        ssb.AppendLine($"var obj = new {this.LocalName}();");
                    }

                    if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.StructuralEnabled))
                    {// IStructuralObject
                        ssb.AppendLine($"(({TinyhandBody.IStructuralObject})obj).SetupStructure(this);");
                    }

                    if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.AddRepeatableReadSemaphore))
                    {
                        ssb.AppendLine($"obj.State = RepeatableReadObjectState.Created;");
                    }

                    ssb.AppendLine($"obj.{this.UniqueLink.TargetName} = key;");
                    ssb.AppendLine($"return obj;");
                }
            }

            if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.EquatableObject))
            {
                this.GenerateGoshujin_EquatableGoshujin(ssb, info);
            }

            if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.IntegralityEnabled))
            {
                this.GenerateGosjujin_Integrality(ssb, info);
            }

            // this.GenerateGoshujin_RemoveInternal(ssb, info);
        }

        ssb.AppendLine();
    }

    internal void GenerateGosjujin_Integrality(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        if (this.UniqueLink is null)
        {
            return;
        }

        ssb.AppendLine();
        ssb.AppendLine("private ulong integralityHash;");
        ssb.AppendLine($"private Dictionary<{this.UniqueLink.TypeObject.FullName}, ulong>? {ValueLinkBody.KeyHashDictionaryName};");
        ssb.AppendLine($"void {ValueLinkBody.IIntegralityObject}.ClearIntegralityHash() => this.integralityHash = 0;");

        using (var methodScope = ssb.ScopeBrace($"ulong {ValueLinkBody.IIntegralityObject}.GetIntegralityHash()"))
        {
            var scopeLock = this.TryCreateLockScope(ssb);
            ssb.AppendLine("return this.GetIntegralityHashCore();");
            scopeLock?.Dispose();
        }

        using (ssb.ScopeBrace("private ulong GetIntegralityHashCore()"))
        {
            ssb.AppendLine("if (this.integralityHash != 0) return this.integralityHash;");

            ssb.AppendLine("byte[]? rent = null;");
            ssb.AppendLine($"var keyLength = Unsafe.SizeOf<{this.UniqueLink.TypeObject.FullName}>();");
            ssb.AppendLine($"var length = checked((keyLength + sizeof(ulong)) * this.{this.UniqueLink.ChainName}.Count);");
            ssb.AppendLine($"Span<byte> span = length <= {ValueLinkBody.StackallocThreshold} ? stackalloc byte[length] : (rent = System.Buffers.ArrayPool<byte>.Shared.Rent(length)).AsSpan(0, length);");
            using (ssb.ScopeBrace("try"))
            {
                ssb.AppendLine("var s = span;");
                using (var scopeFor = ssb.ScopeBrace($"foreach (var x in this.{this.UniqueLink.ChainName})"))
                {
                    ssb.AppendLine($"Unsafe.WriteUnaligned(ref MemoryMarshal.GetReference(s), x.{this.UniqueLink.TargetName});");
                    ssb.AppendLine("s = s.Slice(keyLength);");
                    ssb.AppendLine($"Unsafe.WriteUnaligned(ref MemoryMarshal.GetReference(s), (({ValueLinkBody.IIntegralityObject})x).GetIntegralityHash());");
                    ssb.AppendLine("s = s.Slice(sizeof(ulong));");
                }

                ssb.AppendLine("this.integralityHash = Arc.Crypto.XxHash3.Hash64(span);");
                ssb.AppendLine("return this.integralityHash;");
            }

            using (ssb.ScopeBrace("finally"))
            {
                ssb.AppendLine("if (rent is not null) System.Buffers.ArrayPool<byte>.Shared.Return(rent);");
            }
        }

        this.GenerateGosjujin_Integrality_Differentiate(ssb, info);
        this.GenerateGosjujin_Integrality_Compare(ssb, info);
        this.GenerateGosjujin_Integrality_Integrate(ssb, info);
        this.GenerateGosjujin_Integrality_Integrate2(ssb, info);
    }

    internal ScopingStringBuilder.IScope? TryCreateLockScope(ScopingStringBuilder ssb)
        => this.ObjectAttribute?.Isolation == IsolationLevel.Serializable ? ssb.ScopeBrace("using (this.lockObject.EnterScope())") : null;

    internal void GenerateGosjujin_Integrality_Differentiate(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        using (var methodScope = ssb.ScopeBrace($"BytePool.RentedMemory {ValueLinkBody.IIntegralityGoshujin}.Differentiate(IIntegralityEngine engine, ReadOnlyMemory<byte> request)"))
        {
            if (this.UniqueLink is null)
            {
                ssb.AppendLine("throw new NotImplementedException();");
                return;
            }

            var scopeLock = this.TryCreateLockScope(ssb);

            using (var tryScope = ssb.ScopeBrace("try"))
            {
                ssb.AppendLine("var reader = new TinyhandReader(request.Span);");
                ssb.AppendLine("var state = (IntegralityPacketType)reader.ReadUnsafe<byte>();");

                using (var probeScope = ssb.ScopeBrace("if (state == IntegralityPacketType.Probe)"))
                {
                    ssb.AppendLine("var hash = this.GetIntegralityHashCore();");
                    ssb.AppendLine("var writer = TinyhandWriter.CreateFromBytePool();");
                    var writerScope = ssb.ScopeBrace("try");
                    ssb.AppendLine("writer.WriteUnsafe((byte)IntegralityPacketType.ProbeResponse);");
                    ssb.AppendLine("writer.WriteUnsafe(hash);");

                    using (var hashScope = ssb.ScopeBrace("if (hash != reader.ReadUnsafe<ulong>())"))
                    {
                        ssb.AppendLine("var count = 0;");
                        using (var forScope = ssb.ScopeBrace($"foreach (var x in this.{this.UniqueLink.ChainName})"))
                        {
                            ssb.AppendLine("if (count++ >= engine.MaxItems) break;");
                            ssb.AppendLine($"writer.WriteUnsafe(x.{this.UniqueLink.TargetName});");
                            ssb.AppendLine($"writer.WriteUnsafe((({ValueLinkBody.IIntegralityObject})x).GetIntegralityHash());");
                        }
                    }

                    // ssb.AppendLine($"writer.WriteRawUInt8((byte)IntegralityResult.Success);");
                    ssb.AppendLine("return writer.FlushAndGetRentMemory();");
                    writerScope.Dispose();
                    using (ssb.ScopeBrace("finally"))
                    {
                        ssb.AppendLine("writer.Dispose();");
                    }
                }

                using (var getScope = ssb.ScopeBrace("else if (state == IntegralityPacketType.Get)"))
                {
                    ssb.AppendLine("var writer = TinyhandWriter.CreateFromBytePool();");
                    var writerScope = ssb.ScopeBrace("try");
                    ssb.AppendLine("writer.WriteUnsafe((byte)IntegralityPacketType.GetResponse);");
                    ssb.AppendLine("int written = 0;");

                    using (var readScope = ssb.ScopeBrace("while (!reader.End)"))
                    {
                        ssb.AppendLine($"var key = reader.ReadUnsafe<{this.UniqueLink.TypeObject.FullName}>();");
                        ssb.AppendLine("writer.WriteUnsafe(key);");
                        ssb.AppendLine($"if (this.{this.UniqueLink.ChainName}.FindFirst(key) is {{ }} obj) TinyhandSerializer.SerializeObject(ref writer, obj);");
                        ssb.AppendLine("else writer.WriteNil();");
                        ssb.AppendLine("if (writer.Written <= engine.MaxResponseLength) written = (int)writer.Written;");
                        ssb.AppendLine("else break;");
                    }

                    ssb.AppendLine($"if (written == 0) return IntegralityResultHelper.IncompleteMemory;");
                    ssb.AppendLine("return writer.FlushAndGetRentMemory().Slice(0, written);");
                    writerScope.Dispose();
                    using (ssb.ScopeBrace("finally"))
                    {
                        ssb.AppendLine("writer.Dispose();");
                    }
                }
            }

            ssb.AppendLine("catch { }");
            scopeLock?.Dispose();
            ssb.AppendLine();
            ssb.AppendLine("return IntegralityResultHelper.InvalidDataMemory;");
        }
    }

    internal void GenerateGosjujin_Integrality_Integrate(ScopingStringBuilder ssb, GeneratorInformation info)
    { // IntegralityResult Integrate(Integrality engine, object obj);
        using (var methodScope = ssb.ScopeBrace($"void {ValueLinkBody.IIntegralityGoshujin}.Integrate({ValueLinkBody.Integrality} engine, ref TinyhandReader reader, ref TinyhandWriter writer, ref int integratedObjects)"))
        {
            if (this.UniqueLink is null)
            {
                ssb.AppendLine("throw new NotImplementedException();");
                return;
            }

            var scopeLock = this.TryCreateLockScope(ssb);

            ssb.AppendLine($"if (this.{ValueLinkBody.KeyHashDictionaryName} is null) this.{ValueLinkBody.KeyHashDictionaryName} = new();");
            using (var readScope = ssb.ScopeBrace("while (!reader.End)"))
            {
                ssb.AppendLine($"var key = reader.ReadUnsafe<{this.UniqueLink.TypeObject.FullName}>();");
                ssb.AppendLine("if (reader.TryReadNil()) continue;");
                ssb.AppendLine($"var obj = TinyhandSerializer.DeserializeObject<{this.TypeObject!.FullName}>(ref reader);");
                ssb.AppendLine($"this.{ValueLinkBody.KeyHashDictionaryName}.Remove(key);");
                ssb.AppendLine("if (this.IntegrateObjectCore(engine, obj) == IntegralityResult.Success) integratedObjects++;");
            }

            ssb.AppendLine($"foreach (var x in this.{ValueLinkBody.KeyHashDictionaryName}.Keys) writer.WriteUnsafe(x);");

            scopeLock?.Dispose();
        }
    }

    internal void GenerateGosjujin_Integrality_Integrate2(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        using (var methodScope = ssb.ScopeBrace($"IntegralityResult {ValueLinkBody.IIntegralityGoshujin}.IntegrateObject({ValueLinkBody.Integrality} engine, object? obj)"))
        {
            var scopeLock = this.TryCreateLockScope(ssb);
            ssb.AppendLine("return this.IntegrateObjectCore(engine, obj);");
            scopeLock?.Dispose();
        }

        using (ssb.ScopeBrace($"private IntegralityResult IntegrateObjectCore({ValueLinkBody.Integrality} engine, object? obj)"))
        {
            if (this.UniqueLink is null)
            {
                ssb.AppendLine("throw new NotImplementedException();");
                return;
            }

            ssb.AppendLine($"if (obj is not {this.TypeObject!.FullName} newObj) return IntegralityResult.InvalidData;");
            ssb.AppendLine($"var oldObj = this.{this.UniqueLink.ChainName}.FindFirst(newObj.{this.UniqueLink.TargetName});");
            ssb.AppendLine($"if (!engine.Validate(this, newObj, oldObj)) return IntegralityResult.InvalidData;");
            ssb.AppendLine($"if (oldObj is not null) oldObj.{this.ObjectAttribute!.GoshujinPropertyName} = default;");
            ssb.AppendLine($"else if (this.{this.UniqueLink.ChainName}.Count >= engine.MaxItems) return IntegralityResult.LimitExceeded;");
            ssb.AppendLine($"newObj.{this.ObjectAttribute!.GoshujinPropertyName} = this;");
            ssb.AppendLine("return IntegralityResult.Success;");
        }
    }

    internal void GenerateGosjujin_Integrality_Compare(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        using (var methodScope = ssb.ScopeBrace($"void {ValueLinkBody.IIntegralityGoshujin}.Compare({ValueLinkBody.Integrality} engine, ref TinyhandReader reader, ref TinyhandWriter writer)"))
        {
            if (this.UniqueLink is null)
            {
                ssb.AppendLine("throw new NotImplementedException();");
                return;
            }

            var scopeLock = this.TryCreateLockScope(ssb);

            ssb.AppendLine($"if (this.{ValueLinkBody.KeyHashDictionaryName} is null) this.{ValueLinkBody.KeyHashDictionaryName} = new();");
            ssb.AppendLine($"else this.{ValueLinkBody.KeyHashDictionaryName}.Clear();");
            ssb.AppendLine($"HashSet<{this.UniqueLink.TypeObject.FullName}>? existingKeys = engine.RemoveIfItemNotFound ? new() : null;");
            using (var readScope = ssb.ScopeBrace("while (!reader.End)"))
            {
                ssb.AppendLine($"var key = reader.ReadUnsafe<{this.UniqueLink.TypeObject.FullName}>();");
                ssb.AppendLine("var hash = reader.ReadUnsafe<ulong>();");
                ssb.AppendLine("existingKeys?.Add(key);");
                using (var ifScope = ssb.ScopeBrace($"if (this.{this.UniqueLink.ChainName}.FindFirst(key) is not {ValueLinkBody.IIntegralityObject} obj || obj.GetIntegralityHash() != hash)"))
                {
                    using (ssb.ScopeBrace($"if (this.{ValueLinkBody.KeyHashDictionaryName}.Count < engine.MaxItems && this.{ValueLinkBody.KeyHashDictionaryName}.TryAdd(key, hash))"))
                    {
                        ssb.AppendLine("writer.WriteUnsafe(key);");
                    }
                }
            }

            using (var removeScope = ssb.ScopeBrace("if (existingKeys is not null)"))
            {
                ssb.AppendLine($"List<{this.TypeObject!.FullName}>? list = default;");
                using (var forScope = ssb.ScopeBrace($"foreach (var x in this.{this.UniqueLink.ChainName})"))
                {
                    using (var ifScope = ssb.ScopeBrace($"if (!existingKeys.Contains(x.{this.UniqueLink.TargetName}))"))
                    {
                        ssb.AppendLine("list ??= new();");
                        ssb.AppendLine("list.Add(x);");
                    }
                }

                ssb.AppendLine($"if (list is not null) foreach (var x in list) x.{this.ObjectAttribute!.GoshujinPropertyName} = default;");
            }

            scopeLock?.Dispose();
        }
    }

    internal void GenerateGoshujin_EquatableGoshujin(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        if (this.PrimaryLink is null && this.UniqueLink is null)
        {
            return;
        }

        ssb.AppendLine("/// <summary>Determines whether another owner contains equal objects.</summary>");
        ssb.AppendLine("/// <returns><see langword=\"true\"/> if the owners have the same number of objects, and all objects are equal; otherwise, <see langword=\"false\"/>.</returns>");
        using (var scopeMethod = ssb.ScopeBrace($"public bool ObjectEquals(object? otherObject)"))
        {
            ssb.AppendLine($"if (otherObject is not {this.GoshujinFullName} other) return false;");
            if (this.UniqueLink is not null)
            {
                ssb.AppendLine("if (this.Count != other.Count) return false;");
                using (var scopeForeach = ssb.ScopeBrace("foreach (var x in this)"))
                {
                    ssb.AppendLine($"var y = other.{this.UniqueLink.ChainName}.FindFirst(x.{this.UniqueLink.TargetName});");
                    ssb.AppendLine("if (y is null) return false;");
                    ssb.AppendLine($"if (!((Tinyhand.IEquatableObject)y).ObjectEquals(x)) return false;");
                }
            }
            else
            {
                ssb.AppendLine("if (this.Count != other.Count) return false;");
                ssb.AppendLine($"using var enumerator = this.{this.PrimaryLink!.ChainName}.GetEnumerator();");
                ssb.AppendLine($"using var otherEnumerator = other.{this.PrimaryLink.ChainName}.GetEnumerator();");
                using (var scopeFor = ssb.ScopeBrace("while (enumerator.MoveNext())"))
                {
                    ssb.AppendLine("if (!otherEnumerator.MoveNext() || !((Tinyhand.IEquatableObject)enumerator.Current).ObjectEquals(otherEnumerator.Current)) return false;");
                }

                ssb.AppendLine("return !otherEnumerator.MoveNext();");
            }

            if (this.UniqueLink is not null)
            {
                ssb.AppendLine("return true;");
            }
        }
    }

    internal void GenerateGoshujin_Constructor(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        ssb.AppendLine("/// <summary>Initializes a new owner without objects.</summary>");
        using (var scopeMethod = ssb.ScopeBrace($"public {this.ObjectAttribute!.GoshujinClassName}()"))
        {
            if (this.Links == null)
            {
                return;
            }

            foreach (var link in this.Links)
            {
                if (link.IsSharedOrInvalid)
                {
                    continue;
                }
                else if (link.Type == ChainType.ReverseOrdered)
                {
                    ssb.AppendLine($"this.{link.ChainName} = new(this, static x => x.{this.GoshujinInstanceIdentifier}, static x => ref x.{link.LinkName}, true);");
                }
                else
                {
                    ssb.AppendLine($"this.{link.ChainName} = new(this, static x => x.{this.GoshujinInstanceIdentifier}, static x => ref x.{link.LinkName});");
                }
            }
        }

        ssb.AppendLine();
    }

    internal void GenerateGosjujin_Lock(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        using (var enterScope = ssb.ScopeBrace($"public bool Enter()"))
        {
            ssb.AppendLine("this.lockObject.Enter();");
            ssb.AppendLine("return true;");
        }

        ssb.AppendLine("public void Exit() => this.lockObject.Exit();");
        ssb.AppendLine("public Arc.Threading.LockStruct Lock() => new(this);");
    }

    internal void GenerateGosjujin_Structural(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        ssb.AppendLine();

        ssb.AppendLine($"[IgnoreMember] public {TinyhandBody.IStructuralRoot}? StructuralRoot {{ get; set; }}");
        ssb.AppendLine($"[IgnoreMember] {TinyhandBody.IStructuralObject}? {TinyhandBody.IStructuralObject}.StructuralParent {{ get; set; }}");
        ssb.AppendLine($"[IgnoreMember] int {TinyhandBody.IStructuralObject}.StructuralKey {{ get; set; }} = -1;");

        this.GenerateGosjujin_Structural_SetParent(ssb, info);
        this.GenerateGosjujin_Structural_ReadRecord(ssb, info);

        // this.ObjectAttribute?.Isolation == IsolationLevel.Serializable
        if (this.ObjectAttribute?.Isolation == IsolationLevel.ReadCommitted ||
            this.ObjectAttribute?.Isolation == IsolationLevel.RepeatableRead)
        {
            this.GenerateGosjujin_Structural_StoreData(ssb, info);
            this.GenerateGosjujin_Structural_Delete(ssb, info);
        }
    }

    internal void GenerateGosjujin_Structural_Save(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        ssb.AppendLine($"Task<bool> {TinyhandBody.IStructuralObject}.Save(UnloadMode unloadMode) => this.GoshujinSave(unloadMode);");

        /*using (var scopeMethod = ssb.ScopeBrace($"async Task<bool> {TinyhandBody.IStructuralObject}.Save(UnloadMode unloadMode)"))
        {
            ssb.AppendLine($"if (this is not {ValueLinkBody.IGoshujinSemaphore} s) return true;");

            ssb.AppendLine($"{this.LocalName}[] array;");
            var scopeLock = this.ScopeLock(ssb, "this");

            ssb.AppendLine("if (s.State == GoshujinState.Obsolete) return true;"); // Obsolete
            ssb.AppendLine("else if (unloadMode == UnloadMode.TryUnload && s.AcquisitionCount > 0) return false;"); // Acquired
            ssb.AppendLine("else if (unloadMode != UnloadMode.NoUnload) s.SetUnloading();");

            ssb.AppendLine("array = this.ToArray();");

            scopeLock?.Dispose();

            using (var scopeForeach = ssb.ScopeBrace($"foreach (var x in array)"))
            {
                ssb.AppendLine($"if (x is {TinyhandBody.IStructuralObject} y && await y.Save(unloadMode).ConfigureAwait(false) == false) return false;");
            }

            ssb.AppendLine("if (unloadMode != UnloadMode.NoUnload) s.SetObsolete();");
            ssb.AppendLine("return true;");
        }*/
    }

    internal void GenerateGosjujin_Structural_StoreData(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        ssb.AppendLine($"Task<bool> {TinyhandBody.IStructuralObject}.StoreData(StoreMode storeMode) => this.GoshujinStoreData(storeMode);");
    }

    internal void GenerateGosjujin_Structural_SetParent(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        if (this.PrimaryLink is not null)
        {
            using (var scopeMethod = ssb.ScopeBrace($"void {TinyhandBody.IStructuralObject}.SetupStructure({TinyhandBody.IStructuralObject}? parent, int key)"))
            {
                ssb.AppendLine($"(({TinyhandBody.IStructuralObject})this).SetParentAndKey(parent, key);");
                using (var scopeFor = ssb.ScopeBrace($"foreach (var x in this.{this.PrimaryLink.ChainName})"))
                {
                    ssb.AppendLine($"(({TinyhandBody.IStructuralObject})x).SetupStructure(this);");
                }
            }
        }
    }

    internal void GenerateGosjujin_Structural_Delete(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        ssb.AppendLine($"Task {TinyhandBody.IStructuralObject}.DeleteData(DateTime forceDeleteAfter, bool writeJournal) => this.GoshujinDeleteData(forceDeleteAfter, writeJournal);");
    }

    internal void GenerateGosjujin_Structural_NotifyDataChanged(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        ssb.AppendLine($"public void NotifyDataChanged() => (({TinyhandBody.IStructuralObject})this).StructuralParent?.NotifyDataChanged();");
    }

    internal void GenerateGosjujin_Structural_ReadRecord(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        if (this.UniqueLink?.Target?.TypeObject is null)
        {
            return;
        }

        using (var scopeMethod = ssb.ScopeBrace($"bool {TinyhandBody.IStructuralObject}.ProcessJournalRecord(ref TinyhandReader reader)"))
        {
            ssb.AppendLine("if (!reader.TryReadJournalRecord(out JournalRecordType record)) return false;");

            using (var scopeLocator = ssb.ScopeBrace("if (record == JournalRecordType.Locator)"))
            {// Locator
                var typeObject = this.UniqueLink.Target.TypeObject;
                ssb.AppendLine($"var key = {typeObject.CodeReader()};");
                var keyIsNotNull = typeObject.Kind.IsValueType() ? string.Empty : "key is not null && ";
                ssb.AppendLine($"if ({keyIsNotNull}this.{this.UniqueLink.ChainName}.FindFirst(key) is IStructuralObject obj)");

                ssb.AppendLine("{");
                ssb.IncrementIndent();
                ssb.AppendLine("return obj.ProcessJournalRecord(ref reader);");
                ssb.DecrementIndent();
                ssb.AppendLine("}");
            }

            using (var scopeAdd = ssb.ScopeBrace("else if (record == JournalRecordType.AddItem)"))
            {// AddItem
                ssb.AppendLine("try");
                ssb.AppendLine("{");
                ssb.IncrementIndent();

                ssb.AppendLine($"var obj = TinyhandSerializer.DeserializeObject<{this.LocalName}>(ref reader);");
                ssb.AppendLine("if (obj is not null)");
                ssb.AppendLine("{");
                ssb.IncrementIndent();

                using (var scopeOld = ssb.ScopeBrace($"if (this.{this.UniqueLink.ChainName}.FindFirst(obj.{this.UniqueLink.TargetName}) is {{ }} old)"))
                {
                    ssb.AppendLine($"{this.ValueLinkInternalHelper}.{ValueLinkBody.RemoveFromGoshujinName}(old, null, false);");
                    ssb.AppendLine("((IStructuralObject)old).DeleteData().ConfigureAwait(false).GetAwaiter().GetResult();");
                }

                ssb.AppendLine($"{this.ValueLinkInternalHelper}.{ValueLinkBody.AddToGoshujinName}(obj, this, false);");
                ssb.AppendLine("return true;");
                ssb.DecrementIndent();
                ssb.AppendLine("}");

                ssb.DecrementIndent();
                ssb.AppendLine("}");
                ssb.AppendLine("catch {}");
            }

            using (var scopeRemove = ssb.ScopeBrace("else if (record == JournalRecordType.DeleteItem)"))
            {// Remove
                var typeObject = this.UniqueLink.Target.TypeObject;
                ssb.AppendLine($"var key = {typeObject.CodeReader()};");
                var keyIsNotNull = typeObject.Kind.IsValueType() ? string.Empty : "key is not null && ";
                ssb.AppendLine($"if ({keyIsNotNull}this.{this.UniqueLink.ChainName}.FindFirst(key) is {{ }} obj)");

                ssb.AppendLine("{");
                ssb.IncrementIndent();
                ssb.AppendLine($"{this.ValueLinkInternalHelper}.{ValueLinkBody.RemoveFromGoshujinName}(obj, null, false);");
                ssb.AppendLine("((IStructuralObject)obj).DeleteData().ConfigureAwait(false).GetAwaiter().GetResult();");
                ssb.AppendLine("return true;");
                ssb.DecrementIndent();
                ssb.AppendLine("}");
            }

            ssb.AppendLine("return false;");
        }
    }

    internal void GenerateGoshujin_Tinyhand(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        ssb.AppendLine();
        this.GenerateGoshujin_TinyhandSerialize(ssb, info);
        ssb.AppendLine();
        this.GenerateGoshujin_TinyhandDeserialize(ssb, info);
        ssb.AppendLine();
        this.GenerateGoshujin_TinyhandReconstruct(ssb, info);
        ssb.AppendLine();
        this.GenerateGoshujin_TinyhandClone(ssb, info);
        ssb.AppendLine();
        this.GenerateGoshujin_TinyhandITinyhandSerialize(ssb, info);
    }

    internal void GenerateGoshujin_TinyhandSerialize(ScopingStringBuilder ssb, GeneratorInformation info)
    {// void Serialize(ref TinyhandWriter writer, TinyhandSerializerOptions options);
        using (var scopeMethod = ssb.ScopeBrace($"static void ITinyhandSerializable<{this.GoshujinFullName}>.Serialize(ref TinyhandWriter writer, scoped ref {this.GoshujinFullName}? v, TinyhandSerializerOptions options)"))
        using (var v = ssb.ScopeObject("v"))
        {
            if (this.Kind.IsReferenceType())
            {
                using (var scopeNullCheck = ssb.ScopeBrace($"if ({ssb.FullObject} == null)"))
                {
                    ssb.AppendLine("writer.WriteNil();");
                    ssb.AppendLine("return;");
                }

                ssb.AppendLine();
            }

            if (this.Links == null)
            {
                ssb.AppendLine("writer.WriteNil();");
                return;
            }

            ssb.AppendLine("var number = 0;");
            ssb.AppendLine($"{this.LocalName}[] array;");
            var lockScope = this.ScopeLock(ssb, ssb.FullObject);

            var primaryLink = this.Links.FirstOrDefault(x => x.Primary);
            if (primaryLink != null)
            {// Primary link
                this.GenerateGoshujin_TinyhandSerialize_PrimaryIndex(ssb, info, primaryLink);
            }
            else
            {// No primary link
                this.GenerateGoshujin_TinyhandSerialize_ResetIndex(ssb, info);
                this.GenerateGoshujin_TinyhandSerialize_SetIndex(ssb, info);
            }

            // Chains/Objects
            ssb.AppendLine("writer.WriteArrayHeader(2);");

            // Chains
            ssb.AppendLine();
            ssb.AppendLine($"writer.WriteMapHeader({this.NumberOfValidLinks});");
            foreach (var x in this.Links!.Where(x => x.IsValidLink))
            {
                ssb.AppendLine($"writer.WriteString(\"{x.ChainName}\"u8);");
                ssb.AppendLine($"writer.WriteArrayHeader({ssb.FullObject}.{x.ChainName}.Count);");
                using (var scopeFor2 = ssb.ScopeBrace($"foreach (var x in {ssb.FullObject}.{x.ChainName})"))
                {
                    ssb.AppendLine($"writer.Write(x.{this.SerializeIndexIdentifier});");
                }
            }

            /*if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.AddSyncObject))
            {
                ssb.AppendLine($"if (options.HasUnloadFlag) (({ValueLinkBody.IGoshujinSemaphore}){ssb.FullObject}).SetObsolete();");
            }*/

            if (this.ObjectAttribute?.Isolation == IsolationLevel.RepeatableRead)
            {
                lockScope?.Dispose();
            }

            ssb.AppendLine();

            // Objects
            ssb.AppendLine("writer.WriteArrayHeader(number);");
            ssb.AppendLine($"var formatter = options.Resolver.GetFormatter<{this.LocalName}>();");
            using (var scopeFor = ssb.ScopeBrace("foreach (var x in array)"))
            {
                ssb.AppendLine("formatter.Serialize(ref writer, x, options);");
            }

            if (this.ObjectAttribute?.Isolation != IsolationLevel.RepeatableRead)
            {
                lockScope?.Dispose();
            }
        }
    }

    internal void GenerateGoshujin_TinyhandSerialize_PrimaryIndex(ScopingStringBuilder ssb, GeneratorInformation info, Linkage link)
    {
        ssb.AppendLine($"var max = {ssb.FullObject}.{link.ChainName}.Count;");
        ssb.AppendLine($"array = new {this.LocalName}[max];");

        using (var scopeFor = ssb.ScopeBrace($"foreach (var x in {ssb.FullObject}.{link.ChainName})"))
        {
            ssb.AppendLine("array[number] = x;");
            ssb.AppendLine($"x.{this.SerializeIndexIdentifier} = number++;");
        }

        ssb.AppendLine();
    }

    internal void GenerateGoshujin_TinyhandSerialize_ResetIndex(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        ssb.AppendLine("var max = 0;");

        foreach (var x in this.Links!.Where(x => x.IsValidLink))
        {
            ssb.AppendLine($"max = max > {ssb.FullObject}.{x.ChainName}.Count ? max : {ssb.FullObject}.{x.ChainName}.Count;");
            using (var scopeFor = ssb.ScopeBrace($"foreach (var x in {ssb.FullObject}.{x.ChainName})"))
            {
                ssb.AppendLine($"x.{this.SerializeIndexIdentifier} = -1;");
            }
        }

        ssb.AppendLine();
    }

    internal void GenerateGoshujin_TinyhandSerialize_SetIndex(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        ssb.AppendLine($"array = new {this.LocalName}[max];");

        foreach (var x in this.Links!.Where(x => x.IsValidLink))
        {
            using (var scopeFor = ssb.ScopeBrace($"foreach (var x in {ssb.FullObject}.{x.ChainName})"))
            {
                using (var scopeIf = ssb.ScopeBrace($"if (x.{this.SerializeIndexIdentifier} == -1)"))
                {
                    using (var scopeIf2 = ssb.ScopeBrace("if (number >= max)"))
                    {
                        ssb.AppendLine("max <<= 1;");
                        ssb.AppendLine("Array.Resize(ref array, max);");
                    }

                    ssb.AppendLine("array[number] = x;");
                    ssb.AppendLine($"x.{this.SerializeIndexIdentifier} = number++;");
                }
            }
        }

        ssb.AppendLine();
    }

    internal void GenerateGoshujin_TinyhandDeserialize(ScopingStringBuilder ssb, GeneratorInformation info)
    {// void Deserialize(ref TinyhandReader reader, TinyhandSerializerOptions options);
        using (var scopeMethod = ssb.ScopeBrace($"static void ITinyhandSerializable<{this.GoshujinFullName}>.Deserialize(ref TinyhandReader reader, scoped ref {this.GoshujinFullName}? v, TinyhandSerializerOptions options)"))
        using (var v = ssb.ScopeObject("v"))
        {
            if (this.Kind.IsReferenceType())
            {
                using (var scopeNillCheck = ssb.ScopeBrace($"if (reader.TryReadNil())"))
                {
                    ssb.AppendLine("return;");
                }

                ssb.AppendLine();
                ssb.AppendLine($"{ssb.FullObject} ??= new();");
            }

            if (this.DeserializeChainAutomata == null)
            {
                return;
            }

            // Length (Chains/Objects)
            ssb.AppendLine("var length = reader.ReadArrayHeader();");
            ssb.AppendLine("if (length < 2) throw new TinyhandException(\"ValueLink\");");
            ssb.AppendLine();

            // Skip chains
            ssb.AppendLine("var chainsReader = reader.Fork();");
            ssb.AppendLine("reader.Skip();");

            // Objects: max, array, formatter
            ssb.AppendLine("var max = reader.ReadArrayHeader();");
            ssb.AppendLine($"var array = new {this.LocalName}[max];");
            using (var security = ssb.ScopeSecurityDepth())
            {
                ssb.AppendLine($"var formatter = options.Resolver.GetFormatter<{this.LocalName}>();");
                using (var scopeFor = ssb.ScopeBrace("for (var n = 0; n < max; n++)"))
                {
                    ssb.AppendLine("array[n] = formatter.Deserialize(ref reader, options)!;");
                    ssb.AppendLine($"array[n].{this.GoshujinInstanceIdentifier} = {ssb.FullObject};");
                    /*if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.StructuralEnabled))
                    {// IStructuralObject
                        ssb.AppendLine($"(({TinyhandBody.IStructuralObject})array[n]).SetupStructure(v);"); // -> SetParent()
                    }*/
                }
            }

            ssb.RestoreSecurityDepth();

            // Read flag
            if (this.Links != null)
            {
                ssb.AppendLine();
                foreach (var x in this.Links.Where(x => x.IsValidLink && x.AutoLink))
                {
                    ssb.AppendLine($"var read{x.ChainName} = false;");
                }
            }

            // Chains
            ssb.AppendLine();
            // ssb.AppendLine("reader = chainsReader;"); // reader -> chainsReader
            ssb.AppendLine("var numberOfData = chainsReader.ReadMapHeaderOrEmptyArray();");
            using (var loop = ssb.ScopeBrace("while (numberOfData-- > 0)"))
            {
                this.DeserializeChainAutomata.Generate(ssb, info);
            }

            // Read flag
            if (this.Links != null)
            {// autolink unread chains.
                foreach (var x in this.Links.Where(x => x.IsValidLink && x.AutoLink))
                {
                    ssb.AppendLine();
                    using (var ifUnread = ssb.ScopeBrace($"if (!read{x.ChainName})"))
                    {
                        using (var scopeFor = ssb.ScopeBrace("for (var n = 0; n < max; n++)"))
                        {
                            var prevObject = ssb.FullObject;
                            using (var scopeParameter = ssb.ScopeFullObject("x"))
                            {
                                ssb.AppendLine("var x = array[n];");
                                this.Generate_AddLink(ssb, info, x, prevObject);
                            }
                        }
                    }
                }
            }
        }
    }

    internal void GenerateGoshujin_TinyhandReconstruct(ScopingStringBuilder ssb, GeneratorInformation info)
    {// this.GoshujinFullName? Clone(TinyhandSerializerOptions options);
        using (var scopeMethod = ssb.ScopeBrace($"static void ITinyhandReconstructable<{this.GoshujinFullName}>.Reconstruct([NotNull] scoped ref {this.GoshujinFullName}? v, TinyhandSerializerOptions options)"))
        {
            ssb.AppendLine($"v ??= new {this.GoshujinFullName}();");
        }
    }

    internal void GenerateGoshujin_TinyhandClone(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        using (var scopeMethod = ssb.ScopeBrace($"static {this.GoshujinFullName}? ITinyhandCloneable<{this.GoshujinFullName}>.Clone(scoped ref {this.GoshujinFullName}? v, TinyhandSerializerOptions options)"))
        {
            ssb.AppendLine($"return v == null ? null : TinyhandSerializer.Deserialize<{this.GoshujinFullName}>(TinyhandSerializer.Serialize(v));");
        }
    }

    internal void GenerateGoshujin_TinyhandITinyhandSerialize(ScopingStringBuilder ssb, GeneratorInformation info)
    {// ITinyhandSerializable
        // GetTypeIdentifierCode
        /*if (this.Generics_IsGeneric)
        {// Generics
            ssb.AppendLine($"private static ulong __type_identifier__;");
            ssb.AppendLine($"static ulong ITinyhandSerializable<{this.GoshujinFullName}>.GetTypeIdentifier() => __type_identifier__ != 0 ? __type_identifier__ : (__type_identifier__ = Arc.Visceral.VisceralHelper.TypeToFarmHash64(typeof({this.GoshujinFullName})));");
        }
        else
        {// Non-generics
            ssb.AppendLine($"static ulong ITinyhandSerializable<{this.GoshujinFullName}>.GetTypeIdentifier() => 0x{FarmHash.Hash64(this.GoshujinFullName).ToString("x")}ul;");
        }

        ssb.AppendLine($"ulong ITinyhandSerializable.GetTypeIdentifier() => TinyhandSerializer.GetTypeIdentifierObject<{this.GoshujinFullName}>();");*/

        ssb.AppendLine("void ITinyhandSerializable.Deserialize(ref TinyhandReader reader, TinyhandSerializerOptions options)");
        if (this.Kind.IsReferenceType())
        {
            ssb.AppendLine("{ var rt = this; TinyhandSerializer.DeserializeObject(ref reader, ref rt, options); }");
        }
        else
        {
            ssb.AppendLine("  => TinyhandSerializer.DeserializeObject(ref reader, ref Unsafe.AsRef(in this)!, options);");
        }

        ssb.AppendLine("void ITinyhandSerializable.Serialize(ref TinyhandWriter writer, TinyhandSerializerOptions options)");
        ssb.AppendLine("  => TinyhandSerializer.SerializeObject(ref writer, this, options);");
    }

    internal void GenerateGoshujin_Add(ScopingStringBuilder ssb, GeneratorInformation info)
    {// I've implemented this feature, but I'm wondering if I should enable it due to my coding philosophy.
        if (this.ObjectAttribute?.Isolation == IsolationLevel.RepeatableRead)
        {
            ssb.AppendLine("/// <summary>Adds a record to this owner and its chains. Continue with the returned record, because <c>x</c> becomes obsolete.</summary>");
            ssb.AppendLine("/// <param name=\"x\">The current version of a record.</param>");
            ssb.AppendLine("/// <returns>The new version of the record, or <see langword=\"null\"/> if this owner already contains the unique key, or <c>x</c> is obsolete.</returns>");
            using (var scopeMethod = ssb.ScopeBrace($"public {this.LocalName}? Add({this.LocalName} x)"))
            {
                using (var scopeLock = ssb.ScopeBrace("using (var w = x.TryLock())"))
                {
                    ssb.AppendLine("if (w is null) return null;");
                    ssb.AppendLine($"w.{this.ObjectAttribute!.GoshujinPropertyName} = this; return w.Commit();");
                }
            }
        }
        else
        {
            ssb.AppendLine("/// <summary>Adds an object to this owner and its chains. The object first leaves its previous owner. Objects with the same unique key are not rejected.</summary>");
            ssb.AppendLine("/// <param name=\"x\">The object to add.</param>");
            ssb.AppendLine($"public void Add({this.LocalName} x) => x.{this.ObjectAttribute!.GoshujinPropertyName} = this;");
        }

        // ssb.AppendLine($"public void AddAll(ref TemporaryQueue<{this.LocalName}> queue) {{ foreach (var x in queue) this.Add(x); }}");

        /*using (var scopeParameter = ssb.ScopeObject("x"))
        using (var scopeMethod = ssb.ScopeBrace($"public bool Add({this.LocalName} {ssb.FullObject})"))
        {
            if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.AddGoshujinProperty))
            {// Goshujin property
                ssb.AppendLine($"{ssb.FullObject}.{this.ObjectAttribute!.GoshujinPropertyName} = this;");
                ssb.AppendLine("return true;");
            }
            else
            {// No property
                ssb.AppendLine($"if ({ssb.FullObject}.{this.GoshujinInstanceIdentifier} != null) return false;");

                if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.StructuralEnabled))
                {
                    ssb.AppendLine($"{ssb.FullObject}.StructuralRoot = this.StructuralRoot;");
                }

                var scopeLock = this.ScopeLock(ssb, "this");

                if (this.Links != null)
                {
                    foreach (var link in this.Links)
                    {
                        if (link.AutoLink)
                        {
                            this.Generate_AddLink(ssb, info, link, "this");
                        }
                    }
                }

                ssb.AppendLine("return true;");

                scopeLock?.Dispose();
            }
        }

        ssb.AppendLine();*/

        // Obsolete
        /* using (var scopeParameter = ssb.ScopeObject("x"))
        using (var scopeMethod = ssb.ScopeBrace($"public void Add({this.LocalName} {ssb.FullObject})"))
        {
            using (var scopeIf = ssb.ScopeBrace($"if ({ssb.FullObject}.{this.GoshujinInstanceIdentifier} != null && {ssb.FullObject}.{this.GoshujinInstanceIdentifier} != this)"))
            {
                ssb.AppendLine($"{ssb.FullObject}.{this.GoshujinInstanceIdentifier}.Remove({ssb.FullObject});");
            }

            ssb.AppendLine($"{ssb.FullObject}.{this.GoshujinInstanceIdentifier} = this;");
            if (this.Links != null)
            {
                foreach (var link in this.Links)
                {
                    if (link.AutoLink)
                    {
                        this.Generate_AddLink(ssb, info, link, "this");
                    }
                }
            }
        }

        ssb.AppendLine();*/
    }

    internal void GenerateGoshujin_Remove(ScopingStringBuilder ssb, GeneratorInformation info)
    {// I've implemented this feature, but I'm wondering if I should enable it due to my coding philosophy.
        if (this.ObjectAttribute?.Isolation == IsolationLevel.RepeatableRead)
        {
            ssb.AppendLine("/// <summary>Removes a record from this owner and all chains.</summary>");
            ssb.AppendLine("/// <param name=\"x\">The current version of a record.</param>");
            ssb.AppendLine("/// <returns>The removed record, or <see langword=\"null\"/> if this is not its owner, or <c>x</c> is obsolete.</returns>");
            using (var scopeMethod = ssb.ScopeBrace($"public {this.LocalName}? Remove({this.LocalName} x)"))
            {
                using (var scopeLock = ssb.ScopeBrace("using (var w = x.TryLock())"))
                {
                    ssb.AppendLine($"if (w is null || w.{this.ObjectAttribute!.GoshujinPropertyName} != this) return null;");
                    ssb.AppendLine($"w.{this.ObjectAttribute!.GoshujinPropertyName} = null; return w.Commit();");
                }
            }
        }
        else
        {
            ssb.AppendLine("/// <summary>Removes an object from this owner and all chains.</summary>");
            ssb.AppendLine("/// <param name=\"x\">The object to remove.</param>");
            ssb.AppendLine("/// <returns><see langword=\"true\"/> if the object was removed; <see langword=\"false\"/> if this is not its owner.</returns>");
            ssb.AppendLine($"public bool Remove({this.LocalName} x) => {this.ValueLinkInternalHelper}.{ValueLinkBody.RemoveFromGoshujinName}(x, this);");
        }

        // ssb.AppendLine($"public void RemoveAll(ref TemporaryQueue<{this.LocalName}> queue) {{ foreach (var x in queue) this.Remove(x); }}");

        /*using (var scopeParameter = ssb.ScopeObject("x"))
        using (var scopeMethod = ssb.ScopeBrace($"public bool Remove({this.LocalName} {ssb.FullObject})"))
        {
            if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.AddGoshujinProperty))
            {// Goshujin property
                using (var scopeIf = ssb.ScopeBrace($"if ({ssb.FullObject}.{this.GoshujinInstanceIdentifier} == this)"))
                {
                    ssb.AppendLine($"{ssb.FullObject}.{this.ObjectAttribute!.GoshujinPropertyName} = null;");
                    ssb.AppendLine("return true;");
                }

                using (var scopeElse = ssb.ScopeBrace($"else"))
                {
                    ssb.AppendLine("return false;");
                }
            }
            else
            {// No property
                var scopeLock = this.ScopeLock(ssb, "this");

                if (this.Links != null)
                {
                    foreach (var link in this.Links.Where(a => a.IsValidLink))
                    {
                        if (link.RemovedMethodName != null)
                        {
                            using (var scopeRemove = ssb.ScopeBrace($"if (this.{link.ChainName}.Remove({ssb.FullObject}))"))
                            {
                                ssb.AppendLine($"this.{link.RemovedMethodName}();");
                            }
                        }
                        else
                        {
                            ssb.AppendLine($"this.{link.ChainName}.Remove({ssb.FullObject});");
                        }
                    }
                }

                if (this.PrimaryLink is not null && this.TinyhandAttribute?.Structural == true)
                {
                    this.CodeJournal2(ssb, this.PrimaryLink.Target);
                }

                ssb.AppendLine("return true;");

                scopeLock?.Dispose();
            }
        }

        ssb.AppendLine();*/

        // Obsolete
        /* using (var scopeParameter = ssb.ScopeObject("x"))
        using (var scopeMethod = ssb.ScopeBrace($"public bool Remove({this.LocalName} {ssb.FullObject})"))
        {
            using (var scopeIf = ssb.ScopeBrace($"if ({ssb.FullObject}.{this.GoshujinInstanceIdentifier} == this)"))
            {
                if (this.Links != null)
                {
                    foreach (var link in this.Links)
                    {
                        if (link.Type == ChainType.None)
                        {
                            continue;
                        }
                        else
                        {
                            ssb.AppendLine($"this.{link.ChainName}.Remove({ssb.FullObject});");
                        }
                    }
                }

                ssb.AppendLine($"{ssb.FullObject}.{this.GoshujinInstanceIdentifier} = default!;");
                ssb.AppendLine("return true;");
            }

            using (var scopeElse = ssb.ScopeBrace($"else"))
            {
                ssb.AppendLine("return false;");
            }
        }

        ssb.AppendLine();*/
    }

    internal ScopingStringBuilder.IScope? ScopeLock(ScopingStringBuilder ssb, string objectName)
    {
        if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.AddSerializableSemaphore) ||
            this.ObjectFlag.HasFlag(ValueLinkObjectFlag.AddReadCommittedSemaphore) ||
            this.ObjectFlag.HasFlag(ValueLinkObjectFlag.AddRepeatableReadSemaphore))
        {
            return ssb.ScopeBrace($"using ({objectName}.LockObject.EnterScope())");
        }
        else
        {
            return null;
        }
    }

    internal void GenerateGoshujin_IGoshujin(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        if (this.ObjectAttribute is null)
        {
            return;
        }

        ssb.AppendLine("/// <summary>Removes all objects from all chains. The objects keep this owner.</summary>");
        using (var scopeMethod = ssb.ScopeBrace($"public void ClearChains()"))
        {
            if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.IntegralityEnabled))
            {
                ssb.AppendLine("this.integralityHash = 0;");
            }

            if (this.Links != null)
            {
                foreach (var link in this.Links)
                {
                    if (link.IsSharedOrInvalid)
                    {
                        continue;
                    }
                    else
                    {
                        ssb.AppendLine($"this.{link.ChainName}.Clear();");
                    }
                }
            }
        }

        if (this.PrimaryLink is null ||
            this.ObjectAttribute.Isolation == IsolationLevel.ReadCommitted ||
            this.ObjectAttribute.Isolation == IsolationLevel.RepeatableRead)
        {
            ssb.AppendLine("void IGoshujin.ClearAll() { throw new NotImplementedException(); }");
        }
        else
        {
            ssb.AppendLine("/// <summary>Removes all objects from this owner and all chains.</summary>");
            using (var scopeMethod = ssb.ScopeBrace($"public void ClearAll()"))
            {
                ssb.AppendLine("var count = this.Count;");
                ssb.AppendLine("if (count == 0) return;");
                ssb.AppendLine($"var array = System.Buffers.ArrayPool<{this.LocalName}>.Shared.Rent(count);");
                using (var scopeTry = ssb.ScopeBrace("try"))
                {
                    ssb.AppendLine("var index = 0;");
                    ssb.AppendLine($"foreach (var x in this.{this.PrimaryLink.ChainName}) array[index++] = x;");
                    using (var scopeForeach = ssb.ScopeBrace($"foreach (var x in array.AsSpan(0, count))"))
                    {// RemoveFromGoshujin
                        // ssb.AppendLine($"x.{this.ObjectAttribute.GoshujinPropertyName} = default;");
                        ssb.AppendLine($"{this.ValueLinkInternalHelper}.{ValueLinkBody.RemoveFromGoshujinName}(x, this);");
                    }
                }

                using (var scopeFinally = ssb.ScopeBrace("finally"))
                {
                    ssb.AppendLine($"System.Buffers.ArrayPool<{this.LocalName}>.Shared.Return(array, clearArray: true);");
                }
            }
        }

        if (this.PrimaryLink is not null)
        {
            ssb.AppendLine($"IEnumerable IGoshujin.EnumerateObjects() => this.{this.PrimaryLink.ChainName};");
        }
        else
        {
            ssb.AppendLine($"IEnumerable IGoshujin.EnumerateObjects() => System.Array.Empty<object>();");
        }
    }

    internal void GenerateGoshujin_Chain(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        if (this.Links == null)
        {
            return;
        }

        foreach (var link in this.Links)
        {
            if (link.IsSharedOrInvalid)
            {
                continue;
            }

            ssb.AppendLine($"/// <summary>{GetChainSummary(link)}</summary>");
            if (link.Type == ChainType.Ordered || link.Type == ChainType.ReverseOrdered || link.Type == ChainType.Unordered)
            {
                ssb.AppendLine($"public {link.Type.ChainTypeToName()}<{link.Target!.TypeObjectWithNullable!.FullNameWithNullable}, {this.LocalName}> {link.ChainName} {{ get; }}");
            }
            else
            {
                ssb.AppendLine($"public {link.Type.ChainTypeToName()}<{this.LocalName}> {link.ChainName} {{ get; }}");
            }
        }
    }

    internal void GenerateGoshujinProperty(ScopingStringBuilder ssb, GeneratorInformation info)
    {
        var goshujinAccessibility = this.ObjectAttribute!.Restricted ? "internal " : "public ";
        var isPartial = this.IsPartialGoshujin ? "partial " : string.Empty;
        if (!this.IsPartialGoshujin)
        {// The declaration of a partial property has its own documentation.
            ssb.AppendLine($"/// <summary>{this.GetGoshujinPropertySummary()}</summary>");
        }

        using (var scopeProperty = ssb.ScopeBrace($"{goshujinAccessibility}{isPartial}{this.ObjectAttribute!.GoshujinClassName}? {this.ObjectAttribute!.GoshujinPropertyName}"))
        {
            ssb.AppendLine($"get => this.{this.GoshujinInstanceIdentifier};");
            if (this.ObjectAttribute.Isolation == IsolationLevel.None ||
                this.ObjectAttribute.Isolation == IsolationLevel.Serializable)
            {
                ssb.AppendLine($"set => {this.ValueLinkInternalHelper}.{ValueLinkBody.SetGoshujinName}(this, value);");
            }
        }

        ssb.AppendLine();
    }

    internal static string GetChainSummary(Linkage link)
    {
        var summary = link.Type switch
        {
            ChainType.LinkedList => "Gets the linked list of the objects.",
            ChainType.StackList => "Gets the stack of the objects.",
            ChainType.QueueList => "Gets the queue of the objects.",
            ChainType.Ordered => $"Gets the objects sorted by <c>{link.TargetName}</c> in ascending order.",
            ChainType.ReverseOrdered => $"Gets the objects sorted by <c>{link.TargetName}</c> in descending order.",
            ChainType.Unordered => $"Gets the hash table of the objects with the key <c>{link.TargetName}</c>.",
            ChainType.Observable => "Gets the list of the objects, which reports its changes.",
            ChainType.SlidingList => "Gets the sliding window of the objects. Set its capacity with <c>Resize</c>, and add the objects yourself.",
            _ => "Gets the list of the objects.",
        };

        if (link.Primary)
        {
            summary += " It contains every object of the owner.";
        }
        else if (!link.AutoLink && link.Type != ChainType.SlidingList)
        {
            summary += " Objects are not added automatically.";
        }

        return summary;
    }

    internal string GetValueSummary(Linkage main, Linkage[] sub)
    {
        var actions = new List<string>();
        var chains = sub.Prepend(main).Where(x => x.IsValidLink).Select(x => $"<c>{x.ChainName}</c>").ToArray();
        if (chains.Length > 0)
        {
            actions.Add($"updates {string.Join(" and ", chains)}");
        }

        if (main.AutoNotify && this.PropertyChangedDeclaration != DeclarationCondition.NotDeclared)
        {
            var eventName = this.PropertyChangedDeclaration == DeclarationCondition.ExplicitlyDeclared ? this.ObjectAttribute!.PropertyChangedEventName : "PropertyChanged";
            actions.Add($"raises <c>{eventName}</c>");
        }

        var summary = $"Gets or sets <c>{main.TargetName}</c>.";
        return actions.Count == 0 ? summary : $"{summary} A change {string.Join(", and ", actions)}.";
    }

    internal string GetGoshujinSummary()
        => this.ObjectAttribute!.Isolation switch
        {
            IsolationLevel.Serializable => "Contains the objects of this model and their chains. Hold <c>LockObject</c> while you use the owner, its chains, or a value property of an object.",
            IsolationLevel.ReadCommitted => "Contains the objects of this model and their chains. Use <c>TryGet</c>, <c>TryLock</c>, and <c>Delete</c> to access their data. Hold <c>LockObject</c> only while you use the chains or <c>Count</c>.",
            IsolationLevel.RepeatableRead => "Contains the records of this model and their chains. Use <c>TryGet</c> to read a record, and <c>TryLock</c> to create, change, or delete one. Hold <c>LockObject</c> only while you use the chains, <c>Count</c>, or <c>foreach</c>.",
            _ => "Contains the objects of this model and their chains. It has no lock: use it from a single thread, or protect it with your own lock.",
        };

    internal string GetGoshujinPropertySummary()
        => this.ObjectAttribute!.Isolation switch
        {
            IsolationLevel.ReadCommitted => "Gets the owner of this object.",
            IsolationLevel.RepeatableRead => $"Gets the owner of this record. To change it, set <c>{this.ObjectAttribute.GoshujinPropertyName}</c> of a writer, or use <c>Add</c> or <c>Remove</c> of the owner.",
            _ => "Gets or sets the owner of this object. Setting it removes the object from all chains of the previous owner, and adds it to the chains of the new one.",
        };

    internal bool ContainTinyhandObjectAttribute()
    {
        if (this.ObjectFlag.HasFlag(ValueLinkObjectFlag.TinyhandObject))
        {
            return true;
        }

        if (this.Children != null)
        {
            return this.Children.Any(a => a.ContainTinyhandObjectAttribute());
        }

        return false;
    }

    internal bool IsPartialProperty
        => this.symbol is IPropertySymbol ps && ps.IsPartialDefinition;

    internal static string NameOrField(ValueLinkObject obj, string name)
        => obj.IsPartialProperty ? "field" : $"this.{name}";
}
