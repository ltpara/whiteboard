# Classroom phrase catalog

classroom-phrases.json starts empty so the application does not silently replace model output with unreviewed translations. Each entry must contain direction, source, translation, and approval. Only entries whose approval is approved are used. A phrase matches only as a complete input after normalization of Unicode compatibility forms, whitespace, English casing, and terminal punctuation.
