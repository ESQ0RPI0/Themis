using System.Text.Json.Serialization;
namespace Rldc.Common;
[JsonPolymorphic(TypeDiscriminatorPropertyName="type")]
[JsonDerivedType(typeof(ChoiceAnswer),"choice")]
[JsonDerivedType(typeof(ScoreAnswer),"score")]
[JsonDerivedType(typeof(NoulAnswer),"noul")]
public abstract record DecisionAnswer;
