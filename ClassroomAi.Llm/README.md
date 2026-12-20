# ClassroomAi.Llm

This project implements `ILocalConversationService` and `IGrammarFeedbackService` using LLamaSharp's CPU backend. The service targets .NET Standard 2.0, while native assets must match the consuming host's runtime identifier and architecture. Whiteboard currently targets Windows x64.

Pass an explicit directory to `LocalTutorOptions`. It must contain the GGUF named by the package manifest. The service validates the complete manifest before loading weights and keeps a single model session behind a serialized work queue. Use a caller-owned cancellation token and dispose asynchronously when the host session ends.

Conversation replies are short English tutor prompts. Grammar feedback is returned as source ranges and is validated against the exact input string. The model can still produce incorrect suggestions, so the UI leaves the transcript intact and marks corrections for teacher review.

The optional Gemma 4 E2B IT Q4_K_M GGUF model is separate from this assembly and is licensed under Apache-2.0. The LLamaSharp libraries use MIT. The standalone model package carries its own pinned version, file hash and notices.
