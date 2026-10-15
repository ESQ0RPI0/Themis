using Themis.Common.Answers;
using System.Text.Json.Serialization;
namespace Themis.Common;

/// <summary>Provides the common base type for typed decision answers.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(ChoiceAnswer), "choice")]
[JsonDerivedType(typeof(ScoreAnswer), "score")]
[JsonDerivedType(typeof(NoulAnswer), "noul")]
public abstract record DecisionAnswer;
